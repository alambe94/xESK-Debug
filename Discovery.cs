// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class Board
{
    public string Host, Id, Address;
    // Index zero is the prompt. Never substitute a different board for a saved value.
    internal static int PickerIndex(IList<Board> boards, string value)
    {
        if (value.Length == 0) return boards.Count == 1 ? 1 : 0;
        for (int i = 0; i < boards.Count; ++i)
            if (String.Equals(boards[i].Host, value, StringComparison.Ordinal)) return i + 1;
        return 0;
    }

    public override string ToString() { return Host + "    " + Id + "    " + Address; }
}

// xESK replies to a legacy unicast PTR query with PTR, SRV, TXT and A
// together. Keep each answer scoped to its interface and datagram.
internal static class Discovery
{
    const string Service = "_xlogic._tcp.local";
    internal static bool LocalName(string name)
    {
        return Regex.IsMatch(name, @"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.local\z");
    }

    static int Word(byte[] b, int i)
    {
        if (i + 2 > b.Length) throw new FormatException();
        return 256 * b[i] + b[i+1];
    }

    static string Name(byte[] b, ref int pos)
    {
        var labels = new List<string>();
        int i = pos, end = -1, length = 0;
        for (int steps = 0; steps < 128 && i < b.Length; ++steps) {
            int n = b[i++];
            if (n == 0) {
                pos = end < 0 ? i : end;
                return String.Join(".", labels).ToLowerInvariant();
            }
            if ((n & 192) == 192) {
                int pointer = Word(b, i-1) & 16383;
                if (pointer < 12 || pointer >= i-1) throw new FormatException();
                if (end < 0) end = i+1;
                i = pointer;
                continue;
            }
            length += n + 1;
            if (n > 63 || length > 254 || i+n > b.Length) throw new FormatException();
            for (int j = i; j < i+n; ++j)
                if (b[j] < 32 || b[j] > 126 || b[j] == '.') throw new FormatException();
            labels.Add(Encoding.ASCII.GetString(b, i, n));
            i += n;
        }
        throw new FormatException();
    }

    internal static Board Parse(byte[] b, int id, string sender)
    {
        try {
            if (b.Length < 12 || b.Length > 4096 || Word(b, 0) != id ||
                (Word(b, 2) & 0xfa0f) != 0x8000 || Word(b, 4) != 1) return null;
            int pos = 12;
            if (Name(b, ref pos) != Service || Word(b, pos) != 12 || Word(b, pos+2) != 1) return null;
            pos += 4;
            int count = Word(b, 6) + Word(b, 8) + Word(b, 10);
            if (count > 64) return null;
            string instance = null, srv = null, txt = null, host = null, identity = null;
            bool control = false;
            var addresses = new HashSet<string>();
            for (int record = 0; record < count; record++) {
                string owner = Name(b, ref pos);
                int type = Word(b, pos), cls = Word(b, pos+2);
                bool expired = Word(b, pos+4) == 0 && Word(b, pos+6) == 0;
                int size = Word(b, pos+8);
                pos += 10;
                int end = pos + size;
                if (end > b.Length) return null;
                if ((cls & 32767) == 1 && !expired) {
                    if (type == 12 && owner == Service) {
                        if (instance != null) return null;
                        instance = Name(b, ref pos);
                        if (pos != end || !instance.EndsWith("." + Service, StringComparison.Ordinal)) return null;
                    } else if (type == 33 && size >= 7 && Word(b, pos+4) == 5555) {
                        if (srv != null) return null;
                        srv = owner;
                        pos += 6;
                        host = Name(b, ref pos);
                        if (pos != end || !LocalName(host)) return null;
                    } else if (type == 16) {
                        if (txt != null) return null;
                        txt = owner;
                        while (pos < end) {
                            int n = b[pos++];
                            if (pos+n > end) return null;
                            string item = Encoding.ASCII.GetString(b, pos, n);
                            if (item == "proto=xesk-control") control = true;
                            if (Regex.IsMatch(item, @"\Aid=[0-9a-fA-F]{12}\z"))
                                identity = item.Substring(3).ToLowerInvariant();
                            pos += n;
                        }
                    } else if (type == 1 && size == 4 &&
                               new IPAddress(new byte[] { b[pos], b[pos+1], b[pos+2], b[pos+3] }).ToString() == sender)
                        addresses.Add(owner);
                }
                pos = end;
            }
            if (instance == null || srv != instance || txt != instance || !control ||
                identity == null || !addresses.Contains(host)) return null;
            return new Board { Host=host, Id=identity, Address=sender };
        } catch (FormatException) { return null; }
    }

    internal static List<Board> Browse()
    {
        var boards = new SortedDictionary<string, Board>();
        var sockets = new List<UdpClient>();
        var group = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
        int id = new Random().Next(1, 65536);
        byte[] query = Encoding.ASCII.GetBytes("\0\0\0\0\0\u0001\0\0\0\0\0\0\u0007_xlogic\u0004_tcp\u0005local\0\0\u000c\0\u0001");
        query[0] = (byte)(id >> 8);
        query[1] = (byte)(id & 255);
        try {
            foreach (var net in NetworkInterface.GetAllNetworkInterfaces()) {
                if (!net.SupportsMulticast || net.OperationalStatus != OperationalStatus.Up ||
                    net.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var entry in net.GetIPProperties().UnicastAddresses) {
                    if (entry.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    UdpClient client = null;
                    try {
                        client = new UdpClient(new IPEndPoint(entry.Address, 0));
                        client.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface,
                                                      entry.Address.GetAddressBytes());
                        client.Send(query, query.Length, group);
                        sockets.Add(client);
                    } catch (SocketException) { if (client != null) client.Close(); }
                }
            }
            var timer = Stopwatch.StartNew();
            bool retry = true;
            while (sockets.Count != 0 && timer.ElapsedMilliseconds < 1600) {
                bool resend = retry && timer.ElapsedMilliseconds >= 700;
                if (resend) retry = false;
                foreach (var client in sockets) {
                    try {
                        if (resend) client.Send(query, query.Length, group);
                        for (int i = 0; i < 16 && client.Available > 0; ++i) {
                            IPEndPoint from = null;
                            byte[] data = client.Receive(ref from);
                            if (from.Port != 5353) continue;
                            Board board = Parse(data, id, from.Address.ToString());
                            if (board != null && boards.Count < 64) boards[board.Id] = board;
                        }
                    } catch (SocketException) { /* Another interface may still have a reply. */ }
                }
                Thread.Sleep(25);
            }
        } finally { foreach (var client in sockets) client.Close(); }
        return new List<Board>(boards.Values);
    }
}
