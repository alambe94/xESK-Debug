// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal static class Probe
{
    const string Prefix = @"\\?\usb#vid_1209&pid_0003&mi_0";
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out int size, ref Guid guid, string dev, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string dev, [Out] char[] data, int size, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);
    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent, uint node, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint node, StringBuilder id, int length, int flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sa,
                                             uint disposition, uint flags, IntPtr template);
    [StructLayout(LayoutKind.Sequential)]
    struct Pipe { public int Type; public byte Id; public ushort Size; public byte Interval; }
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr handle);
    [DllImport("winusb.dll")]
    static extern bool WinUsb_Free(IntPtr handle);
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_QueryPipe(IntPtr h, byte setting, byte index, out Pipe pipe);
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_SetPipePolicy(IntPtr h, byte pipe, uint policy, uint size, ref uint value);
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_WritePipe(IntPtr h, byte pipe, byte[] data, int size, out int count, IntPtr ov);
    [DllImport("winusb.dll", SetLastError=true)]
    static extern bool WinUsb_ReadPipe(IntPtr h, byte pipe, [Out] byte[] data, int size, out int count, IntPtr ov);

    // Enumerate present interfaces only. Reading the composite parent's ID
    // avoids opening a busy debugger. Windows may uppercase the instance ID.
    internal static string Serial(string value)
    {
        if (System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[xX][eE][sS][kK][0-9a-fA-F]{12}\z"))
            return "xESK" + value.Substring(4).ToLowerInvariant();
        return value;
    }

    static SortedDictionary<string, string[]> Paths()
    {
        var result = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        var guid = new Guid("CDB3B5AD-293B-4663-AA36-1AAE46463776");
        int size;
        if (CM_Get_Device_Interface_List_SizeW(out size, ref guid, null, 0) != 0 || size > 1048576)
            throw new IOException("Cannot enumerate USB devices.");
        var data = new char[size];
        if (CM_Get_Device_Interface_ListW(ref guid, null, data, size, 0) != 0)
            throw new IOException("USB list changed. Scan again.");
        foreach (string path in new string(data).Split('\0')) {
            if (!path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
            int end = path.LastIndexOf('#');
            if (end <= Prefix.Length+1 || path[Prefix.Length+1] != '#') continue;
            int lane = path[Prefix.Length] - '5';
            if (lane < 0 || lane > 1) continue;
            uint node, parent;
            var id = new StringBuilder(256);
            if (CM_Locate_DevNodeW(out node, path.Substring(4,end-4).Replace('#','\\'), 0) != 0 ||
                CM_Get_Parent(out parent,node,0) != 0 || CM_Get_Device_IDW(parent,id,id.Capacity,0) != 0) continue;
            string serial = id.ToString().Substring(id.ToString().LastIndexOf('\\')+1);
            if (!serial.StartsWith("xESK", StringComparison.OrdinalIgnoreCase)) continue;
            serial = Serial(serial);
            if (!result.ContainsKey(serial)) result.Add(serial,new string[2]);
            if (result[serial][lane] != null) throw new IOException("Duplicate USB lane. Connect one probe.");
            result[serial][lane] = path;
        }
        return result;
    }

    internal static List<Board> UsbBoards()
    {
        var list = new List<Board>();
        foreach (var entry in Paths()) {
            var paths = entry.Value;
            string lanes = paths[0] == null ? "DAP2" : paths[1] == null ? "DAP1" : "DAP1 + DAP2";
            list.Add(new Board { Host=entry.Key, Id=lanes, Address="USB" });
        }
        return list;
    }

    static void Require(bool ok)
    {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    static byte[] Usb(string serial, int lane)
    {
        var devices = Paths();
        if (serial.Length == 0 && devices.Count == 1)
            foreach (var key in devices.Keys) serial = key;
        string[] paths;
        if (!devices.TryGetValue(Serial(serial), out paths) || paths[lane-1] == null)
            throw new IOException("Select a connected USB board with this DAP lane.");
        using (var file = CreateFileW(paths[lane-1], 0xc0000000, 0, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero)) {
            Require(!file.IsInvalid);
            IntPtr h;
            Require(WinUsb_Initialize(file, out h));
            try {
                byte input = 0, output = 0;
                Pipe pipe;
                for (byte i=0; i<16 && WinUsb_QueryPipe(h,0,i,out pipe); ++i) {
                    if (pipe.Type != 2) continue;
                    if ((pipe.Id & 128) == 0) output = pipe.Id;
                    else input = pipe.Id;
                }
                if (input == 0 || output == 0) throw new IOException("Missing DAP bulk endpoints.");
                uint ms = 2000;
                Require(WinUsb_SetPipePolicy(h,input,3,4,ref ms));
                Require(WinUsb_SetPipePolicy(h,output,3,4,ref ms));
                int n;
                Require(WinUsb_WritePipe(h,output,new byte[] {0,3},2,out n,IntPtr.Zero));
                if (n != 2) throw new IOException("Incomplete DAP request.");
                byte[] data = new byte[1024];
                Require(WinUsb_ReadPipe(h,input,data,data.Length,out n,IntPtr.Zero));
                Array.Resize(ref data,n);
                return data;
            } finally { WinUsb_Free(h); }
        }
    }

    static byte[] Tcp(string host, int lane)
    {
        using (var client = new TcpClient(AddressFamily.InterNetwork)) {
            var pending = client.BeginConnect(host,4440+lane,null,null);
            using (var signal = pending.AsyncWaitHandle)
                if (!signal.WaitOne(3000)) throw new IOException("Connection timed out.");
            client.EndConnect(pending);
            client.ReceiveTimeout = client.SendTimeout = 2000;
            using (var stream = client.GetStream())
            using (var reader = new BinaryReader(stream)) {
                stream.Write(new byte[] {68,65,80,0,2,0,1,0,0,3},0,10);
                if (reader.ReadUInt32() != 0x504144) throw new IOException("Unexpected DAP header.");
                int size = reader.ReadUInt16();
                if (size < 3 || size > 1024 || reader.ReadUInt16() != 2)
                    throw new IOException("Invalid DAP frame.");
                byte[] result = reader.ReadBytes(size);
                if (result.Length != size) throw new IOException("Incomplete DAP frame.");
                return result;
            }
        }
    }

    // DAP_Info(Serial Number) only. Do not issue Connect, reset or target transfers.
    internal static string Check(string link, string board, int lane)
    {
        if ((link != "TCP" && link != "USB") || (lane != 1 && lane != 2))
            throw new ArgumentException("Invalid DAP selection.");
        byte[] data = link == "TCP" ? Tcp(board,lane) : Usb(board,lane);
        string expected = "ESKDUALDAP01-" + (lane == 1 ? "A" : "B");
        if (data.Length < 3 || data[0] != 0 || data[1] > data.Length-2 ||
            Encoding.ASCII.GetString(data,2,data[1]).TrimEnd('\0') != expected)
            throw new IOException("Unexpected probe identity for DAP" + lane + ".");
        return expected;
    }
}
