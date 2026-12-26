using LangWindow.Core;
using System.Text;
using System.Diagnostics;

static class Checks
{
    internal static void Run(string root)
    {
        void Test(bool ok, string detail)
        {
            if (!ok) throw new Exception(detail);
            Console.WriteLine("OK " + detail);
        }
        var transitions = new ActivationPolicy("a.exe");
        Test(!transitions.Enter("A.exe",false) && transitions.Enter("b.exe",false) &&
            !transitions.Enter("B.exe",false), "one request per application transition");
        Test(!transitions.Enter("",false) && !transitions.Enter("b.exe",false), "manual choice after input popup");
        Test(!transitions.Enter("c.exe",true) && !transitions.Enter("c.exe",false), "pause does not reset manual choice");
        Test(!transitions.Enter("@settings",false) && transitions.Enter("c.exe",false), "return from own settings");
        Directory.CreateDirectory(root);
        string ini = Path.Combine(root, Guid.NewGuid().ToString("N") + ".ini");
        string special = "Это 10%20 [#;]= тест.exe";
        var s = new SettingsStore(ini);
        Test(!s.ReadOnly && s.Default == "KEEP", "Defaults");
        s.Update(["One.exe",special], "EN", "RU", ["other.exe"]);
        var old = File.ReadAllBytes(ini);
        s.Update(["a.exe"],"KEEP");
        s = new(ini);
        Test(old.SequenceEqual(File.ReadAllBytes(ini+".bak")), "Backup complete before replace");
        Test(s.Resolve("ONE.EXE") == "EN" && s.Resolve(special) == "EN" && s.Manual.Contains("other.exe"), "UTF-16, encoding, names");
        Test(s.Resolve("a.exe") == "KEEP" && s.Resolve("some.exe") == "RU" && s.Resolve("a.exe","one.exe") == "KEEP", "Priority");
        s.Update(["a.exe"], "");
        Test(s.Resolve("a.exe") == "RU" && s.Resolve("a.exe", "one.exe") == "EN", "Reset and host");
        using (var locked = File.Open(ini+".bak", FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bool refused = false;
            try { s.Update(["one.exe"], "RU"); } catch (IOException) { refused = true; }
            Test(refused && s.Resolve("one.exe") == "EN" && new SettingsStore(ini).Resolve("one.exe") == "EN", "Rollback on failed backup");
        }
        s.Update(Enumerable.Range(0, 4000).Select(n => $"Тест {n}.exe"), "RU");
        Test(new SettingsStore(ini).Rules.Count == 4002, "Over 64 KiB");
        Test(!Catalog.LocalPath(@"\\unavailable\item.exe") && !SettingsStore.Valid(@"dir\app.exe"), "Local names");
        Test(SettingsStore.Valid("x.exe") && !SettingsStore.Valid("a?.exe") && !SettingsStore.Valid("x.exe.cmd"),"invalid names");
        Test(Catalog.Shortcut([1,2,3]) == null,"truncated link");
        var legacy = Path.Combine(root,Guid.NewGuid().ToString("N") + ".ini");
        File.WriteAllText(legacy,"[General]\r\nDefault=RU\r\n[Rules]\r\nOne.exe=KEEP\r\nTwo.exe=EN\r\nError.exe=ZZ\r\n[Manual]\r\nМой%20файл.exe=1",Encoding.Unicode);
        s.Update(theme:"DARK",motion:"MAX");
        s.Update(import: new SettingsStore(legacy));
        s = new(ini);
        Test(s.Default=="RU" && s.Rules.Count==2 && s.Manual.Contains("Мой файл.exe") && s.Theme=="DARK" && s.Motion=="MAX","legacy import and display preferences");
        Test(new SettingsStore(ini+".bak").Rules.Count==4002,"previous data after import");
        using (var locked = File.Open(legacy,FileMode.Open,FileAccess.Read,FileShare.None))
            Test(new SettingsStore(legacy).ReadOnly,"read error protection");
        var c = new Catalog();
        var sw = Stopwatch.StartNew();
        c.Scan(["SomeManual.exe"], early => Console.WriteLine($"early {early.Length} after {sw.ElapsedMilliseconds}ms"));
        Test(c.Items.ContainsKey("cmd.exe") && c.Items.ContainsKey("SomeManual.exe") && c.Items.Values.Any(p => p.Running), "Catalog");
        Console.WriteLine($"all {c.Items.Count}, store {c.Items.Values.Count(p=>p.Store)}, windows {c.Items.Values.Count(p=>p.Open)}, partial {c.Missed}, {sw.ElapsedMilliseconds}ms");
        Test(c.Items.ContainsKey("notepad.exe") && c.Items["notepad.exe"].Title == "Блокнот", "Localized title");
    }
}
