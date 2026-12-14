// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class Setup : Form
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string[] Rates = { "100", "1000", "4000", "7407" };
    static string FileInKit(string name)
    {
        string path = Path.Combine(Root, name);
        if (!File.Exists(path)) throw new FileNotFoundException("Extract the complete package. Missing " + name);
        return path.Replace('\\', '/');
    }

    static string Host(string address)
    {
        IPAddress ip;
        address = address.ToLowerInvariant();
        if (address.EndsWith(".local.", StringComparison.Ordinal))
            address = address.Substring(0, address.Length - 1);
        if (!Discovery.LocalName(address) &&
            (!IPAddress.TryParse(address, out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
             ip.ToString() != address))
            throw new ArgumentException("Enter a board.local name or IPv4 address without a port.");
        return address;
    }

    static string Generate(string folder, string file, string link, string lane,
                           string protocol, string rate, string address,
                           string cpu = "", string ap = "", string debugBase = "")
    {
        bool demo = file == "";
        bool cortexR = cpu != "";
        if (cortexR && (demo || (cpu != "R4F" && cpu != "R5F")))
            throw new ArgumentException("Choose a Cortex-R profile and its matching ELF.");
        bool big;
        folder = Path.GetFullPath(demo ? Path.Combine(Root, "demo") : folder);
        string elf = demo ? FileInKit("demo/counter.elf") : Path.GetFullPath(file).Replace('\\', '/');
        if (!Directory.Exists(folder) || !File.Exists(elf)) throw new ArgumentException("Choose a project and an existing ARM ELF.");
        using (BinaryReader input = new BinaryReader(File.OpenRead(elf))) {
            if (input.ReadUInt32() != 0x464c457f || input.ReadByte() != 1)
                throw new ArgumentException("Choose a 32-bit ELF.");
            int encoding = input.ReadByte();
            big = encoding == 2;
            if (encoding != 1 && !(big && cortexR)) throw new ArgumentException("Unsupported ELF byte order.");
            input.BaseStream.Position = 18;
            if (input.ReadUInt16() != (big ? 0x2800 : 40)) throw new ArgumentException("Choose an ARM ELF.");
        }
        if ((lane != "1" && lane != "2") || (protocol != "swd" && protocol != "jtag") ||
            Array.IndexOf(Rates, rate) < 0 || (link != "USB" && link != "TCP"))
            throw new ArgumentException("Invalid connection settings.");
        var commands = new List<string> { "set xESK_LANE " + lane, "set xESK_TRANSPORT " + protocol,
                                          "set xESK_KHZ " + rate };
        string identityHost = "";
        if (link == "TCP") {
            address = Host(address);
            if (Discovery.LocalName(address)) identityHost = address + "-";
            commands.Add("set xESK_HOST " + address);
        } else if (address != "") {
            if (!Regex.IsMatch(address, @"\A[a-zA-Z0-9_-]{1,100}\z"))
                throw new ArgumentException("Invalid USB serial.");
            address = Probe.Serial(address);
            identityHost = address + "-";
            commands.Add("set xESK_SERIAL " + address);
        }

        string identity = "";
        if (cortexR) {
            byte index;
            if (!Regex.IsMatch(ap, @"\A[0-9]{1,3}\z") || !Byte.TryParse(ap, out index))
                throw new ArgumentException("Enter the debug AP number (0 to 255 decimal).");
            if (!Regex.IsMatch(debugBase, @"\A0[xX][0-9A-Fa-f]{1,8}\z") || (Convert.ToUInt32(debugBase, 16) & 4095) != 0)
                throw new ArgumentException("Enter the 4 KiB aligned core debug base in hex (0x...).");
            debugBase = "0x" + Convert.ToUInt32(debugBase, 16).ToString("X8");
            identity = cpu + "-AP" + index + "-" + debugBase + "-";
            commands.Add("set xESK_CPU " + cpu);
            commands.Add("set xESK_AP " + index);
            commands.Add("set xESK_BASE " + debugBase);
            commands.Add("set xESK_ENDIAN " + (big ? "big" : "little"));
        }
        string prefix = "xESK DAP" + lane + " / " + link + " / " + protocol.ToUpperInvariant() + " - ";
        if (cortexR) prefix += "Cortex-" + cpu + " ";
        var configs = new List<Dictionary<string, object>>();
        foreach (bool attach in demo ? new bool[] { false } : cortexR ? new bool[] { true } : new bool[] { true, false }) {
            var c = new Dictionary<string, object> {
                {"name", prefix + (demo ? "RAM counter" : attach ? "Attach" : "Flash and debug")},
                {"type", "cortex-debug"}, {"request", attach ? "attach" : "launch"},
                {"cwd", folder.Replace('\\', '/')}, {"executable", elf},
                {"servertype", "openocd"}, {"serverpath", FileInKit("openocd/bin/openocd.exe")},
                {"gdbPath", FileInKit("gdb/bin/arm-none-eabi-gdb.exe")},
                {"armToolchainPath", Path.GetDirectoryName(FileInKit("gdb/bin/arm-none-eabi-objdump.exe")).Replace('\\','/')},
                {"searchDir", new string[] { Root.Replace('\\','/') + "openocd/share/openocd/scripts" }},
                {"configFiles", new string[] { FileInKit(cortexR ? "cortex-r.cfg" : "tm4c1294.cfg") }},
                {"openOCDPreConfigLaunchCommands", commands}
            };
            if (cortexR) {
                c["overrideAttachCommands"] = new string[] { "monitor halt" };
                c["overrideResetCommands"] = new string[] { "monitor halt" };
            } else if (demo) {
                string[] load = { "monitor reset halt", "load", "set $sp = 0x20008000", "set $pc = main" };
                c["overrideLaunchCommands"] = load;
                c["overrideResetCommands"] = load;
                c["breakAfterReset"] = true;
            } else if (!attach) {
                c["runToEntryPoint"] = "main";
            }
            configs.Add(c);
        }
        var workspace = new {
            folders = new[] { new { path = "." } },
            extensions = new { recommendations = new[] { "marus25.cortex-debug" } },
            launch = new { version = "0.2.0", configurations = configs }
        };
        string path = Path.Combine(folder, "xESK-" + identity + identityHost + link + "-DAP" + lane + "-" + protocol + ".code-workspace");
        string data = new JavaScriptSerializer().Serialize(workspace);
        if (File.Exists(path) && File.ReadAllText(path) == data) return path;
        if (File.Exists(path)) throw new IOException("A different workspace already exists. Rename it before regenerating:\n" + path);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(data);
        return path;
    }

    ComboBox Choice(string title, int y, params string[] values)
    {
        LabelAt(title, y);
        var c = new ComboBox { Left=164, Top=y, Width=365, DropDownStyle=ComboBoxStyle.DropDownList };
        c.Items.AddRange(values);
        c.SelectedIndex = 0;
        Controls.Add(c);
        return c;
    }
    Label LabelAt(string text, int y)
    {
        var l = new Label { Text=text, Left=16, Top=y+4, AutoSize=true };
        Controls.Add(l);
        return l;
    }
    TextBox Field(int y)
    {
        var t = new TextBox { Left=164, Top=y, Width=365 };
        Controls.Add(t);
        return t;
    }
    Button ActionButton(string title, int x, int y, int width)
    {
        var b = new Button { Text=title, Left=x, Top=y, Width=width, Height=28 };
        Controls.Add(b);
        return b;
    }
    Setup()
    {
        Text = "xESK Debug   |   TM4C / Cortex-R";
        Font = new System.Drawing.Font("Segoe UI", 10);
        ClientSize = new System.Drawing.Size(550, 566);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        var mode = Choice("Project", 18, "TM4C1294XL RAM counter demo", "My TM4C1294XL firmware",
                          "Cortex-R4F - attach", "Cortex-R5F - attach");
        var link = Choice("Connection", 56, "USB", "TCP");
        var hint = LabelAt("Serial (optional)", 132);
        var address = Field(132);
        var picker = Choice("Discovered board", 94, "Looking for USB boards...");
        picker.Width = 257;
        picker.DropDownWidth = 490;
        var scan = ActionButton("Find boards", 427, 92, 102);
        picker.Enabled = false;
        var lane = Choice("DAP port", 170, "DAP1  /  USB interface 5", "DAP2  /  USB interface 6");
        int generation = 0;
        picker.SelectedIndexChanged += delegate {
            Board board = picker.SelectedItem as Board;
            if (board != null) address.Text = board.Host;
        };
        scan.Click += async delegate {
            bool usb = link.Text == "USB";
            int request = ++generation;
            scan.Enabled = picker.Enabled = false;
            picker.Items.Clear();
            picker.Items.Add("Looking for xESK boards...");
            picker.SelectedIndex = 0;
            List<Board> found = null;
            try {
                found = await System.Threading.Tasks.Task.Run(() => usb ? Probe.UsbBoards() : Discovery.Browse());
            } catch (System.Net.NetworkInformation.NetworkInformationException) { }
              catch (System.Net.Sockets.SocketException) { }
              catch (IOException) { }
            if (IsDisposed || request != generation) return;
            scan.Enabled = true;
            picker.Items.Clear();
            if (found == null || found.Count == 0) {
                picker.Items.Add(found == null ? "Scan failed. Enter host below" : "None found. Enter manually");
                picker.SelectedIndex = 0;
                return;
            }
            picker.Items.Add("Choose a board (" + found.Count + ")");
            foreach (var board in found) picker.Items.Add(board);
            picker.Enabled = true;
            picker.SelectedIndex = found.Count == 1 && address.Text.Length == 0 ? 1 : 0;
        };
        link.SelectedIndexChanged += delegate {
            ++generation;
            bool tcp = link.Text == "TCP";
            int selected = lane.SelectedIndex;
            lane.Items.Clear();
            lane.Items.AddRange(tcp ? new string[] { "DAP1  /  TCP 4441", "DAP2  /  TCP 4442" }
                                    : new string[] { "DAP1  /  USB interface 5", "DAP2  /  USB interface 6" });
            lane.SelectedIndex = selected;
            hint.Text = tcp ? "Host or IPv4" : "Serial (optional)";
            address.Text = "";
            picker.Items.Clear();
            picker.Enabled = false;
            scan.Enabled = true;
            scan.PerformClick();
        };
        var protocol = Choice("Protocol", 208, "SWD", "JTAG");
        var rate = Choice("Clock (kHz)", 246, Rates);
        rate.SelectedIndex = 1;
        var folder = Field(284);
        var file = Field(322);
        var project = ActionButton("Project folder...", 16, 283, 138);
        var browse = ActionButton("Select ELF...", 16, 321, 138);
        folder.Enabled = file.Enabled = project.Enabled = browse.Enabled = false;
        var ap = Field(360);
        var debugBase = Field(398);
        var apLabel = LabelAt("Debug AP (dec)", 360);
        var baseLabel = LabelAt("Debug base (hex)", 398);
        ap.Visible = debugBase.Visible = apLabel.Visible = baseLabel.Visible = false;
        var note = LabelAt("Requires Cortex-Debug. The RAM demo resets the target.", 436);
        mode.SelectedIndexChanged += delegate {
            folder.Enabled = file.Enabled = project.Enabled = browse.Enabled = mode.SelectedIndex != 0;
            bool r = mode.SelectedIndex >= 2;
            ap.Visible = debugBase.Visible = apLabel.Visible = baseLabel.Visible = r;
            protocol.SelectedIndex = r ? 1 : 0;
            ap.Text = debugBase.Text = "";
            note.Text = r ? "Attach halts one core. Use the AP and debug base from your SoC manual."
                          : "Requires Cortex-Debug. The RAM demo resets the target.";
        };
        project.Click += delegate {
            using (var f = new FolderBrowserDialog())
                if (f.ShowDialog() == DialogResult.OK) folder.Text = f.SelectedPath;
        };
        browse.Click += delegate {
            using (var f = new OpenFileDialog { Filter="ARM ELF|*.elf;*.out;*.axf|All files|*.*" })
                if (f.ShowDialog() == DialogResult.OK) {
                    file.Text = f.FileName;
                    if (folder.Text == "") folder.Text = Path.GetDirectoryName(file.Text);
                }
        };
        var create = ActionButton("Create workspace", 338, 476, 191);
        var install = ActionButton("Install tools", 16, 476, 143);
        var test = ActionButton("Test DAP", 172, 476, 146);
        var status = LabelAt("", 514);
        status.AutoSize = false;
        status.Width = 514;
        status.Height = 42;
        status.Text = Dependencies.Complete() ? "GDB and OpenOCD found." : "Install GDB and OpenOCD before creating a workspace.";
        bool busy = false;
        Func<System.Threading.Tasks.Task<bool>> ensureTools = async () => {
            if (Dependencies.Complete()) {
                status.Text = "GDB and OpenOCD found.";
                return true;
            }
            if (MessageBox.Show("Download missing Arm GDB from GitHub and OpenOCD via nightly.link? " +
                    "Downloads are checked against pinned SHA-256 hashes and installed beside this wizard.",
                    Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return false;
            busy = true;
            install.Enabled = create.Enabled = false;
            status.Text = "Downloading and verifying tools...";
            try {
                await System.Threading.Tasks.Task.Run(() => Dependencies.Install());
                status.Text = "GDB and OpenOCD installed.";
                return true;
            } catch (Exception ex) {
                status.Text = "Tool setup failed. See README for manual installation.";
                MessageBox.Show(ex.Message, Text);
                return false;
            } finally {
                busy = false;
                install.Enabled = create.Enabled = true;
            }
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (busy && e.CloseReason == CloseReason.UserClosing) {
                e.Cancel = true;
                status.Text = "Please wait until tool installation finishes.";
            }
        };
        install.Click += async delegate { await ensureTools(); };
        test.Click += async delegate {
            string transport = link.Text;
            int port = lane.SelectedIndex + 1;
            string target = address.Text.Trim();
            string caption = transport + " DAP" + port;
            test.Enabled = false;
            status.Text = "Checking " + caption + "...";
            try {
                if (transport == "TCP") target = Host(target);
                string serial = await System.Threading.Tasks.Task.Run(() => Probe.Check(transport,target,port));
                if (!IsDisposed) status.Text = caption + " replied " + serial + ". Target not tested.";
            } catch (Exception ex) {
                if (!IsDisposed) status.Text = caption + " failed. " + ex.Message;
            } finally { if (!IsDisposed) test.Enabled = true; }
        };
        Shown += delegate { scan.PerformClick(); };
        create.Click += async delegate {
            try {
                if (file.Enabled && (file.Text.Trim()=="" || folder.Text.Trim()==""))
                    throw new ArgumentException("Select your project folder and executable.");
                if (!await ensureTools()) return;
                if (link.Text == "USB" && address.Text.Trim() == "" &&
                    (picker.Items.Count > 2 || !scan.Enabled))
                    throw new ArgumentException("Wait for discovery and select one USB board.");
                string path = Generate(folder.Text, file.Enabled ? file.Text : "", link.Text, (lane.SelectedIndex+1).ToString(),
                                       protocol.Text.ToLowerInvariant(), rate.Text, address.Text.Trim(),
                                       mode.SelectedIndex == 2 ? "R4F" : mode.SelectedIndex == 3 ? "R5F" : "",
                                       ap.Text.Trim(), debugBase.Text.Trim());
                if (MessageBox.Show("Open this workspace now? Install the recommended Cortex-Debug extension, then press F5.\n\n" + path,
                                    Text, MessageBoxButtons.YesNo) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute=true });
            } catch (Exception ex) { MessageBox.Show(ex.Message, Text); }
        };
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0) {
            try {
                if (args.Length == 1 && args[0] == "--install-tools") {
                    Dependencies.Install();
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--discover-usb") {
                    Console.WriteLine(new JavaScriptSerializer().Serialize(Probe.UsbBoards()));
                    return 0;
                }
                if (args.Length == 4 && args[0] == "--test-dap") {
                    Console.WriteLine(Probe.Check(args[1], args[1] == "TCP" ? Host(args[2]) : args[2], Int32.Parse(args[3])));
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--discover") {
                    Console.WriteLine(new JavaScriptSerializer().Serialize(Discovery.Browse()));
                    return 0;
                }
                if ((args.Length != 8 && args.Length != 11) || args[0] != "--generate") return 2;
                if (args.Length == 11 && args[8] == "") return 2;
                Array.Resize(ref args, 11);
                Generate(args[1], args[2], args[3], args[4], args[5], args[6], args[7], args[8] ?? "", args[9], args[10]);
                return 0;
            } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        Application.EnableVisualStyles();
        Application.Run(new Setup());
        return 0;
    }
}
