// Where Windows keeps startup items, and the operations on them.
//   Registry : HKCU/HKLM ...\Run (+ 32-bit), RunOnce
//   Folders  : user + all-users Startup folders
//   Tasks    : Task Scheduler tasks with an "at log on" / "at startup" trigger
// Enable/disable uses Explorer\StartupApproved — the same switch as Task
// Manager's Startup tab — so both always agree. Deleting keeps a backup.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Suite.Core;

namespace RunManager
{
    enum ItemKind { Registry, Folder, Task }

    sealed class StartupItem
    {
        public ItemKind Kind;
        public string Name = "", Command = "", Program = "", Args = "";
        public string Source = "";      // short label shown in the list
        public string Location = "";    // full key / folder / task path
        public bool Enabled = true, CanToggle = true, AllUsers, FileMissing, IsWindowsTask;
        public string Publisher = "";
        public DateTime? DisabledAt;

        // registry
        public RegistryHive Hive;
        public RegistryView View;
        public string KeyPath, ValueName, ApprovedKey;
        // folder
        public string FilePath;
        // task
        public string TaskPath;

        public string Id => Kind + "|" + Hive + "|" + View + "|" + KeyPath + "|" + ValueName + "|" + FilePath + "|" + TaskPath;
    }

    static class Elevation
    {
        public static bool IsAdmin
        {
            get
            {
                try { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }

        /// <summary>Starts this exe again with a UAC prompt. False if the user said no.</summary>
        public static bool RelaunchAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch { return false; }
        }
    }

    static class Scanner
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunOnceKey = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
        public const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        static readonly (RegistryHive Hive, RegistryView View, string Key, string Approved, string Label, bool AllUsers)[] RegSources =
        {
            (RegistryHive.CurrentUser,  RegistryView.Registry64, RunKey,     "Run",   "Registry · this user",           false),
            (RegistryHive.LocalMachine, RegistryView.Registry64, RunKey,     "Run",   "Registry · all users",           true),
            (RegistryHive.LocalMachine, RegistryView.Registry32, RunKey,     "Run32", "Registry · all users (32-bit)",  true),
            (RegistryHive.CurrentUser,  RegistryView.Registry64, RunOnceKey, null,    "RunOnce · this user",            false),
            (RegistryHive.LocalMachine, RegistryView.Registry64, RunOnceKey, null,    "RunOnce · all users",            true),
        };

        public static List<StartupItem> ScanAll(List<string> warnings)
        {
            var list = new List<StartupItem>();
            foreach (var src in RegSources)
            {
                if (src.View == RegistryView.Registry32 && !Environment.Is64BitOperatingSystem) continue;
                try { ScanRegistry(list, src.Hive, src.View, src.Key, src.Approved, src.Label, src.AllUsers); }
                catch (Exception ex) { warnings.Add(src.Label + ": " + ex.Message); }
            }
            try { ScanFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "Startup folder · this user", false); }
            catch (Exception ex) { warnings.Add("Startup folder: " + ex.Message); }
            try { ScanFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "Startup folder · all users", true); }
            catch (Exception ex) { warnings.Add("Startup folder (all users): " + ex.Message); }
            try { ScanTasks(list); }
            catch (Exception ex) { warnings.Add("Task Scheduler: " + ex.Message); }

            foreach (var it in list) FillFileInfo(it);
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        static void ScanRegistry(List<StartupItem> list, RegistryHive hive, RegistryView view, string keyPath, string approved, string label, bool allUsers)
        {
            using (var root = RegistryKey.OpenBaseKey(hive, view))
            using (var k = root.OpenSubKey(keyPath))
            {
                if (k == null) return;
                foreach (string name in k.GetValueNames())
                {
                    if (string.IsNullOrEmpty(name)) continue;   // (Default)
                    string cmd = Convert.ToString(k.GetValue(name, "", RegistryValueOptions.None)) ?? "";
                    var it = new StartupItem
                    {
                        Kind = ItemKind.Registry, Name = name, Command = cmd, Source = label, AllUsers = allUsers,
                        Hive = hive, View = view, KeyPath = keyPath, ValueName = name, ApprovedKey = approved,
                        Location = (hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER\\" : "HKEY_LOCAL_MACHINE\\") +
                                   (view == RegistryView.Registry32 ? keyPath.Replace(@"Software\", @"Software\WOW6432Node\") : keyPath),
                        CanToggle = approved != null,
                    };
                    var split = CommandLine.Split(cmd);
                    it.Program = split.Program;
                    it.Args = split.Args;
                    if (approved != null) ReadApproved(it, hive, approved, name);
                    list.Add(it);
                }
            }
        }

        static void ScanFolder(List<StartupItem> list, string folder, RegistryHive hive, string label, bool allUsers)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder))
            {
                string fn = Path.GetFileName(file);
                if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if ((File.GetAttributes(file) & FileAttributes.Hidden) != 0) continue;
                var it = new StartupItem
                {
                    Kind = ItemKind.Folder, Name = Path.GetFileNameWithoutExtension(file), FilePath = file, Source = label,
                    AllUsers = allUsers, Hive = hive, ApprovedKey = "StartupFolder", ValueName = fn, Location = file,
                };
                if (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var (target, args) = Shortcut.Read(file);
                    it.Program = target ?? "";
                    it.Args = args ?? "";
                    it.Command = target != null ? CommandLine.Join(target, args) : file;
                }
                else { it.Program = file; it.Command = file; }
                ReadApproved(it, hive, "StartupFolder", fn);
                list.Add(it);
            }
        }

        static void ReadApproved(StartupItem it, RegistryHive hive, string approved, string valueName)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = root.OpenSubKey(ApprovedRoot + approved))
                {
                    var data = k?.GetValue(valueName) as byte[];
                    it.Enabled = StartupApproved.IsEnabled(data);
                    it.DisabledAt = StartupApproved.DisabledAt(data);
                }
            }
            catch { it.Enabled = true; }
        }

        static void ScanTasks(List<StartupItem> list)
        {
            dynamic svc = TaskService.Connect();
            if (svc == null) return;
            var stack = new Stack<dynamic>();
            stack.Push(svc.GetFolder("\\"));
            while (stack.Count > 0)
            {
                dynamic folder = stack.Pop();
                dynamic tasks;
                try { tasks = folder.GetTasks(1); } catch { tasks = null; }   // 1 = include hidden
                int taskCount = 0;
                try { taskCount = tasks == null ? 0 : (int)tasks.Count; } catch { }
                for (int i = 1; i <= taskCount; i++)   // COM collections are 1-based; index instead of foreach (safer late-bound)
                    {
                        try
                        {
                            dynamic t = tasks[i];
                            var info = TaskXml.Parse((string)t.Xml);
                            if (info == null) continue;
                            string path = t.Path;
                            var it = new StartupItem
                            {
                                Kind = ItemKind.Task, Name = t.Name, TaskPath = path, Location = path,
                                Source = "Task Scheduler · " + info.Triggers.ToLowerInvariant(),
                                Enabled = t.Enabled,
                                Program = info.HasExec ? info.Command : "",
                                Args = info.Arguments,
                                Command = info.HasExec ? CommandLine.Join(info.Command, info.Arguments) : info.Command,
                                IsWindowsTask = path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase),
                            };
                            if (!string.IsNullOrEmpty(info.Author) && it.Publisher == "") it.Publisher = info.Author;
                            list.Add(it);
                        }
                        catch { }
                    }
                dynamic subs;
                try { subs = folder.GetFolders(0); } catch { subs = null; }
                int subCount = 0;
                try { subCount = subs == null ? 0 : (int)subs.Count; } catch { }
                for (int i = 1; i <= subCount; i++) { try { stack.Push(subs[i]); } catch { } }
            }
        }

        /// <summary>Full path of the program (searches PATH for bare names), publisher, missing flag.</summary>
        static void FillFileInfo(StartupItem it)
        {
            string p = Resolve(it.Program);
            if (p != null)
            {
                it.Program = p;
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(p);
                    if (!string.IsNullOrWhiteSpace(vi.CompanyName)) it.Publisher = vi.CompanyName.Trim();
                }
                catch { }
            }
            else if (!string.IsNullOrEmpty(it.Program) && Path.IsPathRooted(it.Program)) it.FileMissing = true;
        }

        public static string Resolve(string program)
        {
            if (string.IsNullOrWhiteSpace(program) || program.StartsWith("(")) return null;
            try
            {
                if (Path.IsPathRooted(program)) return File.Exists(program) ? program : null;
                var dirs = new List<string> { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) };
                dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
                foreach (var d in dirs)
                {
                    if (string.IsNullOrWhiteSpace(d)) continue;
                    string c = Path.Combine(d.Trim(), program);
                    if (File.Exists(c)) return c;
                    if (!Path.HasExtension(program) && File.Exists(c + ".exe")) return c + ".exe";
                }
            }
            catch { }
            return null;
        }
    }

    static class TaskService
    {
        public static dynamic Connect()
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type == null) return null;
            dynamic svc = Activator.CreateInstance(type);
            svc.Connect();
            return svc;
        }

        public static (string Folder, string Name) SplitPath(string path)
        {
            int i = path.LastIndexOf('\\');
            return i <= 0 ? ("\\", path.TrimStart('\\')) : (path.Substring(0, i), path.Substring(i + 1));
        }

        public static dynamic Get(string path)
        {
            dynamic svc = Connect();
            var (folder, name) = SplitPath(path);
            return svc.GetFolder(folder).GetTask(name);
        }
    }

    static class Shortcut
    {
        public static (string Target, string Args) Read(string lnk)
        {
            try
            {
                var type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return (null, null);
                dynamic shell = Activator.CreateInstance(type);
                dynamic sc = shell.CreateShortcut(lnk);
                string target = sc.TargetPath;
                string args = sc.Arguments;
                return (string.IsNullOrWhiteSpace(target) ? null : target, args);
            }
            catch { return (null, null); }
        }
    }

    /// <summary>A deleted item that can be put back.</summary>
    sealed class Backup
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Kind = "", Name = "", Source = "", Command = "", When = "";
        public string Hive = "", View = "", KeyPath = "", ValueName = "", ValueKind = "", Value = "";   // registry
        public string OriginalPath = "", BackupFile = "";                                             // folder + task xml
        public string TaskPath = "";
    }

    static class Ops
    {
        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RunManager");
        static readonly string BackupDir = Path.Combine(DataDir, "deleted");
        static readonly string IndexFile = Path.Combine(BackupDir, "index.json");

        /// <summary>True when the item lives somewhere only an administrator can change.</summary>
        public static bool NeedsAdmin(StartupItem it) => it.AllUsers && !Elevation.IsAdmin;

        static Exception AccessDenied(Exception ex) =>
            ex is UnauthorizedAccessException || ex is System.Security.SecurityException ||
            (ex is COMException c && (uint)c.HResult == 0x80070005)
                ? new UnauthorizedAccessException("Administrator rights needed.", ex) : ex;

        // ── enable / disable ────────────────────────────────────────────
        public static void SetEnabled(StartupItem it, bool on)
        {
            try
            {
                if (it.Kind == ItemKind.Task)
                {
                    dynamic t = TaskService.Get(it.TaskPath);
                    t.Enabled = on;
                }
                else
                {
                    if (!it.CanToggle) throw new InvalidOperationException("RunOnce items can't be disabled — delete it instead.");
                    using (var root = RegistryKey.OpenBaseKey(it.Hive, RegistryView.Registry64))
                    using (var k = root.CreateSubKey(Scanner.ApprovedRoot + it.ApprovedKey, true))
                        k.SetValue(it.ValueName, StartupApproved.Make(on, DateTime.UtcNow), RegistryValueKind.Binary);
                }
                it.Enabled = on;
                it.DisabledAt = on ? (DateTime?)null : DateTime.Now;
            }
            catch (Exception ex) { throw AccessDenied(ex); }
        }

        // ── delete (with backup) ────────────────────────────────────────
        public static void Delete(StartupItem it)
        {
            try
            {
                Directory.CreateDirectory(BackupDir);
                var b = new Backup
                {
                    Kind = it.Kind.ToString(), Name = it.Name, Source = it.Source, Command = it.Command,
                    When = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                };
                switch (it.Kind)
                {
                    case ItemKind.Registry:
                        using (var root = RegistryKey.OpenBaseKey(it.Hive, it.View))
                        using (var k = root.OpenSubKey(it.KeyPath, true))
                        {
                            if (k == null) throw new InvalidOperationException("The registry key no longer exists.");
                            b.Hive = it.Hive.ToString(); b.View = it.View.ToString(); b.KeyPath = it.KeyPath; b.ValueName = it.ValueName;
                            b.ValueKind = k.GetValueKind(it.ValueName).ToString();
                            b.Value = Convert.ToString(k.GetValue(it.ValueName, "", RegistryValueOptions.DoNotExpandEnvironmentNames));
                            k.DeleteValue(it.ValueName, false);
                        }
                        RemoveApproved(it);
                        break;
                    case ItemKind.Folder:
                        b.OriginalPath = it.FilePath;
                        b.BackupFile = Path.Combine(BackupDir, b.Id + "_" + Path.GetFileName(it.FilePath));
                        File.Move(it.FilePath, b.BackupFile);
                        RemoveApproved(it);
                        break;
                    case ItemKind.Task:
                        dynamic t = TaskService.Get(it.TaskPath);
                        string xml = t.Xml;
                        b.TaskPath = it.TaskPath;
                        b.BackupFile = Path.Combine(BackupDir, b.Id + ".xml");
                        File.WriteAllText(b.BackupFile, xml, Encoding.Unicode);
                        var (folder, name) = TaskService.SplitPath(it.TaskPath);
                        dynamic svc = TaskService.Connect();
                        svc.GetFolder(folder).DeleteTask(name, 0);
                        break;
                }
                var all = LoadBackups();
                all.Insert(0, b);
                while (all.Count > 100) { TryDeleteFile(all[all.Count - 1].BackupFile); all.RemoveAt(all.Count - 1); }
                SaveBackups(all);
            }
            catch (Exception ex) { throw AccessDenied(ex); }
        }

        static void RemoveApproved(StartupItem it)
        {
            if (it.ApprovedKey == null) return;
            try
            {
                using (var root = RegistryKey.OpenBaseKey(it.Hive, RegistryView.Registry64))
                using (var k = root.OpenSubKey(Scanner.ApprovedRoot + it.ApprovedKey, true))
                    k?.DeleteValue(it.ValueName, false);
            }
            catch { }
        }

        public static bool BackupNeedsAdmin(Backup b) =>
            !Elevation.IsAdmin && (b.Hive == RegistryHive.LocalMachine.ToString() ||
                                   (b.Kind == "Folder" && b.OriginalPath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StringComparison.OrdinalIgnoreCase)));

        // ── restore ─────────────────────────────────────────────────────
        public static void Restore(Backup b)
        {
            try
            {
                switch (b.Kind)
                {
                    case "Registry":
                        var hive = (RegistryHive)Enum.Parse(typeof(RegistryHive), b.Hive);
                        var view = (RegistryView)Enum.Parse(typeof(RegistryView), b.View);
                        var kind = Enum.TryParse(b.ValueKind, out RegistryValueKind vk) && (vk == RegistryValueKind.ExpandString) ? vk : RegistryValueKind.String;
                        using (var root = RegistryKey.OpenBaseKey(hive, view))
                        using (var k = root.CreateSubKey(b.KeyPath, true))
                        {
                            if (k.GetValue(b.ValueName) != null) throw new InvalidOperationException($"An entry named '{b.ValueName}' already exists.");
                            k.SetValue(b.ValueName, b.Value, kind);
                        }
                        break;
                    case "Folder":
                        if (File.Exists(b.OriginalPath)) throw new InvalidOperationException("A file with that name is already in the Startup folder.");
                        File.Move(b.BackupFile, b.OriginalPath);
                        break;
                    case "Task":
                        var psi = new ProcessStartInfo("schtasks.exe", $"/create /tn \"{b.TaskPath}\" /xml \"{b.BackupFile}\"")
                        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                        using (var p = Process.Start(psi))
                        {
                            string err = p.StandardError.ReadToEnd();
                            p.WaitForExit(15000);
                            if (p.ExitCode != 0)
                            {
                                if (err.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0) throw new UnauthorizedAccessException(err.Trim());
                                throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? "schtasks failed." : err.Trim());
                            }
                        }
                        TryDeleteFile(b.BackupFile);
                        break;
                }
                var all = LoadBackups();
                all.RemoveAll(x => x.Id == b.Id);
                SaveBackups(all);
            }
            catch (Exception ex) { throw AccessDenied(ex); }
        }

        public static void Forget(Backup b)
        {
            TryDeleteFile(b.BackupFile);
            var all = LoadBackups();
            all.RemoveAll(x => x.Id == b.Id);
            SaveBackups(all);
        }

        static void TryDeleteFile(string f) { try { if (!string.IsNullOrEmpty(f) && File.Exists(f)) File.Delete(f); } catch { } }

        public static List<Backup> LoadBackups()
        {
            var list = new List<Backup>();
            try
            {
                if (!File.Exists(IndexFile)) return list;
                foreach (var o in MiniJson.Arr(MiniJson.Parse(File.ReadAllText(IndexFile))) ?? new List<object>())
                {
                    var d = MiniJson.Obj(o);
                    if (d == null) continue;
                    string G(string k) => MiniJson.GetString(d, k, "");
                    list.Add(new Backup
                    {
                        Id = G("id"), Kind = G("kind"), Name = G("name"), Source = G("source"), Command = G("command"), When = G("when"),
                        Hive = G("hive"), View = G("view"), KeyPath = G("key"), ValueName = G("value_name"), ValueKind = G("value_kind"),
                        Value = G("value"), OriginalPath = G("original_path"), BackupFile = G("backup_file"), TaskPath = G("task_path"),
                    });
                }
            }
            catch { }
            return list;
        }

        static void SaveBackups(List<Backup> all)
        {
            Directory.CreateDirectory(BackupDir);
            var arr = new List<object>();
            foreach (var b in all)
                arr.Add(new Dictionary<string, object>
                {
                    ["id"] = b.Id, ["kind"] = b.Kind, ["name"] = b.Name, ["source"] = b.Source, ["command"] = b.Command, ["when"] = b.When,
                    ["hive"] = b.Hive, ["view"] = b.View, ["key"] = b.KeyPath, ["value_name"] = b.ValueName, ["value_kind"] = b.ValueKind,
                    ["value"] = b.Value, ["original_path"] = b.OriginalPath, ["backup_file"] = b.BackupFile, ["task_path"] = b.TaskPath,
                });
            File.WriteAllText(IndexFile, MiniJson.Serialize(arr));
        }

        // ── add ─────────────────────────────────────────────────────────
        public static void AddRegistry(string name, string command, bool allUsers)
        {
            try
            {
                var hive = allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = root.CreateSubKey(Scanner.RunKey, true))
                {
                    if (k.GetValue(name) != null) throw new InvalidOperationException($"An entry named '{name}' already exists.");
                    k.SetValue(name, command, RegistryValueKind.String);
                }
            }
            catch (Exception ex) { throw AccessDenied(ex); }
        }

        // ── open ────────────────────────────────────────────────────────
        public static void OpenFileLocation(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("The file was not found.", path);
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        }

        /// <summary>Opens where the entry itself lives: Registry Editor, the Startup folder, or Task Scheduler.</summary>
        public static void OpenEntryLocation(StartupItem it)
        {
            switch (it.Kind)
            {
                case ItemKind.Registry:
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                        k.SetValue("LastKey", "Computer\\" + it.Location);
                    Process.Start(new ProcessStartInfo("regedit.exe") { UseShellExecute = true });
                    break;
                case ItemKind.Folder:
                    OpenFileLocation(it.FilePath);
                    break;
                case ItemKind.Task:
                    Process.Start(new ProcessStartInfo("taskschd.msc") { UseShellExecute = true });
                    break;
            }
        }
    }
}
