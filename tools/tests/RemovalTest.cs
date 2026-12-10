// Really removes devices, drivers, filters and COM port reservations, then checks the result.
// Only runs on a GitHub-hosted computer, which is thrown away afterwards. Never run it on a real PC.
// Network adapters and network names are left out: the computer would lose its connection.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace GhostDrivers
{
    static class RemovalTest
    {
        const string CdClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e965-e325-11ce-bfc1-08002be10318}";
        const string Missing = "GhostDriversMissing", NoFile = "GhostDriversNoFile";
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        static int failures;

        [STAThread]
        static int Main()
        {
            if (!IsDisposable())
            {
                Console.WriteLine("STOPPED: this test only runs on a GitHub-hosted computer. Nothing was changed.");
                return 99;
            }
            Loc.Use("en", null);
            Step("Filters", TestFilters);
            Step("COM ports", TestComPorts);
            Step("Connected devices are protected", TestProtection);

            List<string> connected = ConnectedDevices();
            Step("Devices and drivers in the app", () => RunApp(DriveApp));
            List<string> lost = connected.Except(ConnectedDevices(), StringComparer.OrdinalIgnoreCase).ToList();
            Check("every connected device is still connected (" + connected.Count + ")" + (lost.Count > 0 ? ", lost: " + string.Join(", ", lost) : ""), lost.Count == 0);

            Step("Restore drivers", TestRestore);
            Console.WriteLine(failures == 0 ? "ALL OK" : failures + " FAILED");
            return failures;
        }

        static bool IsDisposable()
        {
            return Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
                && Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted";
        }

        // ── Filters ──────────────────────────────────────

        static void TestFilters()
        {
            using (RegistryKey services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", true))
            using (RegistryKey key = services.CreateSubKey(NoFile))
            {
                key.SetValue("Type", 1, RegistryValueKind.DWord);
                key.SetValue("Start", 3, RegistryValueKind.DWord);
                key.SetValue("ImagePath", @"System32\drivers\" + NoFile + ".sys", RegistryValueKind.ExpandString);
            }
            string[] before = ReadFilters();
            SetFilters(new[] { "disk", Missing, "cdrom", NoFile });

            List<FilterEntry> found = Filters.Find(new ScanReporter(false));
            Check("finds exactly the two broken filters: " + string.Join(", ", found.Select(f => f.ClassName + "/" + f.Service)),
                  found.Select(f => f.Service).OrderBy(x => x).SequenceEqual(new[] { Missing, NoFile }));

            foreach (FilterEntry entry in found)
            {
                string error = Filters.Remove(entry);
                Check("removes " + entry.Service + (error == null ? "" : ": " + error), error == null);
            }
            Check("keeps the working filters in order: " + string.Join(",", ReadFilters()), ReadFilters().SequenceEqual(new[] { "disk", "cdrom" }));

            string[] backups = Directory.GetFiles(Path.Combine(DriverBackup.Root, "Filters"), "*.reg");
            Check("saves two backups", backups.Length == 2);
            string first = backups.First(f => File.ReadAllText(f).Contains(Hex(Missing)));
            int code = DriverBackup.Run("reg.exe", "import \"" + first + "\"");
            Check("the backup puts everything back: " + string.Join(",", ReadFilters()), code == 0 && ReadFilters().SequenceEqual(new[] { "disk", Missing, "cdrom", NoFile }));

            SetFilters(new[] { Missing });
            Check("removes the last filter", Filters.Remove(new FilterEntry { ClassKey = Path.GetFileName(CdClass), ClassName = "CDROM", ValueName = "UpperFilters", Service = Missing }) == null && ReadFilters().Length == 0);
            SetFilters(before);
            Registry.LocalMachine.DeleteSubKeyTree(@"SYSTEM\CurrentControlSet\Services\" + NoFile);
        }

        static string Hex(string text)
        {
            return string.Join(",", System.Text.Encoding.Unicode.GetBytes(text).Select(b => b.ToString("x2")));
        }

        static string[] ReadFilters()
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(CdClass))
                return key.GetValue("UpperFilters") as string[] ?? new string[0];
        }

        static void SetFilters(string[] names)
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(CdClass, true))
                if (names.Length > 0) key.SetValue("UpperFilters", names, RegistryValueKind.MultiString);
                else key.DeleteValue("UpperFilters", false);
        }

        // ── COM ports ────────────────────────────────────

        static void TestComPorts()
        {
            IntPtr database;
            Check("opens the COM port list", ComDBOpen(out database) == 0);
            bool forced;
            int claimed = ComDBClaimPort(database, 77, false, out forced) | ComDBClaimPort(database, 78, false, out forced);
            ComDBClose(database);
            Check("reserves two ports", claimed == 0);

            List<int> unused = ComPorts.FindUnused();
            Check("finds the reserved ports: " + string.Join(",", unused), unused.Contains(77) && unused.Contains(78));
            string error = ComPorts.Release(new[] { 77 });
            unused = ComPorts.FindUnused();
            Check("frees only the chosen port" + (error == null ? "" : ": " + error), error == null && !unused.Contains(77) && unused.Contains(78));
            ComPorts.Release(new[] { 78 });
        }

        // ── Protection ───────────────────────────────────

        static void TestProtection()
        {
            ScanResult scan = DeviceScanner.Scan(null, false);
            HashSet<string> ghosts = new HashSet<string>(scan.Ghosts.Select(g => g.InstanceId), StringComparer.OrdinalIgnoreCase);
            List<string> connected = ConnectedDevices();
            Check("no connected device is listed as a ghost", !connected.Any(ghosts.Contains));

            string victim = connected.FirstOrDefault(id => id.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase)) ?? connected.First(id => id.IndexOf("Net", StringComparison.OrdinalIgnoreCase) < 0);
            Check("refuses to remove a connected device: " + victim, DeviceScanner.Remove(victim) == DeviceScanner.ERROR_NOW_PRESENT);

            string inUse = scan.InfsUsedByPresent.FirstOrDefault(DeviceScanner.IsOemInf);
            if (inUse == null) Console.WriteLine("     no driver package in use here");
            else Check("refuses to delete a driver in use: " + inUse, DeviceScanner.DeleteDriverPackage(inUse) != 0);
            Check("refuses to delete a Windows driver", DeviceScanner.DeleteDriverPackage("disk.inf") != 0);
        }

        static List<string> ConnectedDevices()
        {
            return Output("pnputil.exe", "/enum-devices /connected /format csv").Split('\n').Skip(1)
                .Select(line => line.Split(',')[0].Trim().Trim('"')).Where(id => id.Contains("\\")).ToList();
        }

        // ── The app itself ───────────────────────────────

        static List<string> deletedDrivers = new List<string>();

        static async Task DriveApp(Window window, MainModel model)
        {
            Click(window, "ScanButton");
            await Idle(model);
            Console.WriteLine("     found: " + model.DeviceCount + " devices, " + model.DriverCount + " drivers, " + model.RenumberCount + " numbers");

            model.Backup = true;
            Select(window, "NavDrivers");
            model.SetAllDrivers(true);
            List<string> chosen = model.Drivers.Where(d => d.IsChecked).Select(d => d.OriginalInf + " " + d.Version).ToList();
            await Remove(window, model);
            Report(model.Drivers.Where(d => d.Status == "Failed").Select(d => d.InfName + ": " + d.StatusText));
            Check("all " + chosen.Count + " driver packages deleted", chosen.Count > 0 && model.DriverCount == 0);

            foreach (string name in chosen) Console.WriteLine("       " + name);
            deletedDrivers = chosen;
            Check("a backup for each", Directory.GetDirectories(DriverBackup.DriverFolder).Count(d => Path.GetFileName(d) != "Filters") == chosen.Count);

            Select(window, "NavDevices");
            int devices = model.DeviceCount;
            model.SetAllDevices(true);
            await Remove(window, model);
            Report(model.AllDevices.Where(d => d.Status == "Failed").Select(d => d.Name + " [" + d.InstanceId + "]: " + d.StatusText));
            Check("all " + devices + " ghost devices removed", devices > 0 && model.DeviceCount == 0);

            ScanResult again = DeviceScanner.Scan(null, false);
            Report(again.Ghosts.Select(g => "still there: " + g.Name + " [" + g.InstanceId + "]"));
            Check("a new scan finds nothing left", again.Ghosts.Count == 0 && again.Candidates.Count == 0);
        }

        static async Task Remove(Window window, MainModel model)
        {
            Click(window, "RemoveButton");
            await Task.Delay(300);
            Check("asks first", ((FrameworkElement)window.FindName("ConfirmOverlay")).IsVisible);
            Click(window, "ConfirmOk");
            await Task.Delay(300);
            await Idle(model);
            Console.WriteLine("     " + model.StatusText);
        }

        static async Task Idle(MainModel model)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (model.IsBusy)
            {
                if (clock.Elapsed.TotalMinutes > 4) throw new TimeoutException();
                await Task.Delay(100);
            }
        }

        static void RunApp(Func<Window, MainModel, Task> drive)
        {
            DispatcherTimer timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(300);
            timer.Tick += async (s, e) =>
            {
                timer.Stop();
                Window window = (Window)typeof(App).GetField("window", Hidden).GetValue(null);
                try { await drive(window, (MainModel)typeof(App).GetField("model", Hidden).GetValue(null)); }
                catch (Exception ex) { Check(ex.ToString(), false); }
                window.Close();
            };
            timer.Start();
            typeof(App).GetMethod("Main", Hidden).Invoke(null, new object[] { new string[0] });
        }

        static void Select(Window window, string name) { ((RadioButton)window.FindName(name)).IsChecked = true; }

        static void Click(Window window, string name) { ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

        // ── Restore ──────────────────────────────────────

        static void TestRestore()
        {
            foreach (string inf in Directory.GetFiles(DriverBackup.DriverFolder, "*.inf", SearchOption.AllDirectories))
                Check("restores " + Path.GetFileName(inf), DriverBackup.Restore(inf));

            string list = Output("pnputil.exe", "/enum-drivers");
            foreach (string name in deletedDrivers)
                Check("back in Windows: " + name, list.IndexOf(name.Split(' ')[0], StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ── Helpers ──────────────────────────────────────

        static void Step(string name, Action action)
        {
            Console.WriteLine("== " + name);
            try { action(); }
            catch (Exception ex) { Check(ex.ToString(), false); }
        }

        static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "ok   " : "FAIL ") + name);
            if (!ok) failures++;
        }

        static void Report(IEnumerable<string> lines)
        {
            foreach (string line in lines) Console.WriteLine("     ! " + line);
        }

        static string Output(string tool, string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments);
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            using (Process process = Process.Start(info))
            {
                string text = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return text;
            }
        }

        [DllImport("msports.dll")] static extern int ComDBOpen(out IntPtr database);
        [DllImport("msports.dll")] static extern int ComDBClose(IntPtr database);
        [DllImport("msports.dll")] static extern int ComDBClaimPort(IntPtr database, uint number, bool force, out bool forced);
    }
}
