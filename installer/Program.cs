using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NexusSetup;

/// <summary>
/// Nexus installer: installs VirtualCompanyHQ.exe (Nexus) to
/// %LocalAppData%\Nexus, creates Desktop / Start Menu shortcuts,
/// registers an uninstaller, optional autostart with Windows.
/// Run with --uninstall to remove everything.
/// </summary>
public static class Program
{
    public const string SetupVersion = "3.0.1";
    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexus");
    public static string AppExe => Path.Combine(InstallDir, "VirtualCompanyHQ.exe");
    public static string SetupExe => Path.Combine(InstallDir, "NexusSetup.exe");

    [STAThread]
    public static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--uninstall"))
        {
            Uninstall();
            return;
        }
        Application.Run(new SetupForm());
    }

    /// <summary>
    /// Installs the app and returns Arabic warnings for non-fatal problems
    /// (e.g. a shortcut that could not be saved). Shortcut/autostart
    /// failures never fail the installation itself.
    /// </summary>
    public static List<string> Install(bool desktopShortcut, bool startMenuShortcut, bool autostart)
    {
        var warnings = new List<string>();
        Directory.CreateDirectory(InstallDir);
        // extract the embedded app payload
        var asm = Assembly.GetExecutingAssembly();
        string name = asm.GetManifestResourceNames()
            .First(n => n.EndsWith("payload.exe", StringComparison.OrdinalIgnoreCase));
        using (var stream = asm.GetManifestResourceStream(name)!)
        using (var fs = File.Create(AppExe))
            stream.CopyTo(fs);
        // keep a copy of the installer for uninstall
        string self = Environment.ProcessPath ?? Application.ExecutablePath;
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(SetupExe), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, SetupExe, overwrite: true);

        // Register uninstall + autostart BEFORE shortcuts, so a shortcut
        // problem can never leave a half-registered install behind.
        try
        {
            using var un = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Nexus");
            un.SetValue("DisplayName", "Nexus — نيكسس");
            un.SetValue("DisplayVersion", SetupVersion);
            un.SetValue("Publisher", "Khaled Afify");
            un.SetValue("InstallLocation", InstallDir);
            un.SetValue("DisplayIcon", AppExe);
            un.SetValue("UninstallString", $"\"{SetupExe}\" --uninstall");
            un.SetValue("NoModify", 1);
            un.SetValue("NoRepair", 1);
        }
        catch
        {
            warnings.Add("اتثبّت البرنامج، بس تسجيل إلغاء التثبيت في الويندوز ما تمّش. تقدر تلغي التثبيت بتشغيل NexusSetup.exe --uninstall من مجلد التثبيت.");
        }

        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run");
            if (autostart) run.SetValue("Nexus", $"\"{AppExe}\"");
            else run.DeleteValue("Nexus", throwOnMissingValue: false);
        }
        catch
        {
            if (autostart)
                warnings.Add("اتثبّت البرنامج، بس خيار التشغيل مع الويندوز ما اتفعّلش.");
        }

        if (desktopShortcut)
        {
            string? desktop = FolderOrFallback(
                Environment.SpecialFolder.Desktop,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop"));
            if (desktop == null)
                warnings.Add("اتثبّت البرنامج، بس ما لقيناش مجلد سطح المكتب عشان نعمل الاختصار. شغّل Nexus من مجلد التثبيت:\n" + InstallDir);
            else
                TryCreateShortcut("اختصار سطح المكتب", Path.Combine(desktop, "Nexus.lnk"), warnings: warnings);
        }
        if (startMenuShortcut)
        {
            string? programs = FolderOrFallback(
                Environment.SpecialFolder.Programs,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Start Menu", "Programs"));
            if (programs == null)
                warnings.Add("اتثبّت البرنامج، بس ما لقيناش مجلد قائمة ابدأ عشان نعمل الاختصارات.");
            else
            {
                string dir = Path.Combine(programs, "Nexus");
                TryCreateShortcut("اختصار قائمة ابدأ", Path.Combine(dir, "Nexus.lnk"), warnings: warnings);
                TryCreateShortcut("اختصار إلغاء التثبيت", Path.Combine(dir, "إلغاء تثبيت Nexus.lnk"),
                    SetupExe, "--uninstall", warnings);
            }
        }
        return warnings;
    }

    static string? FolderOrFallback(Environment.SpecialFolder folder, string fallback)
    {
        string path = Environment.GetFolderPath(folder);
        if (!string.IsNullOrWhiteSpace(path)) return path;
        return string.IsNullOrWhiteSpace(fallback) ? null : fallback;
    }

    static void TryCreateShortcut(string label, string lnkPath, string? target = null,
        string arguments = "", List<string>? warnings = null)
    {
        try
        {
            string? dir = Path.GetDirectoryName(lnkPath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            CreateShortcut(lnkPath, target, arguments);
            if (!File.Exists(lnkPath)) throw new IOException("shortcut file was not created");
        }
        catch
        {
            // Non-fatal: the app is installed; only this shortcut is missing.
            warnings?.Add($"اتثبّت البرنامج بنجاح، بس {label} ما اتعملش (ممكن سطح المكتب على OneDrive أو محمي). شغّل Nexus من:\n{AppExe}");
        }
    }

    static void CreateShortcut(string lnkPath, string? target = null, string arguments = "")
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell unavailable");
        dynamic? shell = null;
        dynamic? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)!;
            shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = target ?? AppExe;
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = InstallDir;
            shortcut.Description = "Nexus — نيكسس، مقر الشركة الافتراضية";
            shortcut.Save();
        }
        finally
        {
            if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }

    static void Uninstall()
    {
        var answer = MessageBox.Show(
            "هتلغي تثبيت Nexus من الجهاز؟\nبيانات الشركة (VirtualCompanyData) هتفضل موجودة لو حبيت ترجع.",
            "إلغاء تثبيت Nexus", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        try
        {
            string desktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Nexus.lnk");
            if (File.Exists(desktop)) File.Delete(desktop);
            string menuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nexus");
            if (Directory.Exists(menuDir)) Directory.Delete(menuDir, recursive: true);
            using (var run = Registry.CurrentUser.CreateSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Run"))
                run.DeleteValue("Nexus", throwOnMissingValue: false);
            Registry.CurrentUser.DeleteSubKeyTree(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Nexus", throwOnMissingSubKey: false);
            if (File.Exists(AppExe)) File.Delete(AppExe);
            // self-delete the installer copy after exit
            string bat = Path.Combine(Path.GetTempPath(), "nexus-uninstall.bat");
            File.WriteAllText(bat,
                "@echo off\r\ntimeout /t 2 /nobreak >nul\r\n" +
                $"del /q \"{SetupExe}\" >nul 2>&1\r\ndel \"%~f0\"\r\n");
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"")
                { CreateNoWindow = true, UseShellExecute = false });
            MessageBox.Show("اتلغى تثبيت Nexus. بياناتك لسه في:\n" + InstallDir, "Nexus");
        }
        catch (Exception ex)
        {
            MessageBox.Show("حصلت مشكلة أثناء إلغاء التثبيت:\n" + ex.Message, "Nexus");
        }
    }
}

public class SetupForm : Form
{
    static readonly Color Bg = Color.FromArgb(16, 18, 22);
    static readonly Color Surface = Color.FromArgb(28, 32, 41);
    static readonly Color Amber = Color.FromArgb(232, 163, 61);
    static readonly Color Bone = Color.FromArgb(242, 238, 230);
    static readonly Color Muted = Color.FromArgb(154, 163, 178);

    public SetupForm()
    {
        Text = "تثبيت Nexus — نيكسس";
        Width = 560; Height = 520;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg; ForeColor = Bone;
        Font = new Font("Segoe UI", 11);
        RightToLeft = RightToLeft.Yes;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        Label Lbl(string text, float size, bool bold, Color color) => new()
        {
            Text = text, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color, TextAlign = ContentAlignment.MiddleRight, AutoSize = false
        };

        var title = Lbl("نيكسس — Nexus", 22, true, Amber); title.SetBounds(20, 24, 500, 44);
        var sub = Lbl("مقر شركتك الافتراضية: إدارات ووكلاء AI ومهام وموافقات، في مبنى واحد.", 11, false, Muted);
        sub.SetBounds(20, 72, 500, 34);
        var path = Lbl("هيتثبّت في:\n" + Program.InstallDir, 10, false, Muted);
        path.SetBounds(20, 118, 500, 48);

        CheckBox Opt(string text, bool check, int y)
        {
            var cb = new CheckBox
            {
                Text = text, Checked = check, RightToLeft = RightToLeft.Yes,
                Font = new Font("Segoe UI", 11), ForeColor = Bone
            };
            cb.SetBounds(220, y, 300, 30);
            Controls.Add(cb);
            return cb;
        }
        var desktop = Opt("اختصار على سطح المكتب", true, 190);
        var menu = Opt("اختصار في قائمة ابدأ", true, 228);
        var autostart = Opt("تشغيل مع الويندوز", false, 266);
        var launch = Opt("شغّل Nexus بعد التثبيت", true, 304);

        var status = Lbl("", 11, true, Amber); status.SetBounds(20, 348, 500, 56);
        var install = new Button
        {
            Text = "تثبيت", Width = 190, Height = 46, FlatStyle = FlatStyle.Flat,
            BackColor = Amber, ForeColor = Color.FromArgb(24, 18, 8),
            Font = new Font("Segoe UI", 13, FontStyle.Bold), Cursor = Cursors.Hand
        };
        install.FlatAppearance.BorderSize = 0;
        install.Location = new Point(330, 410);
        install.Click += (_, _) =>
        {
            install.Enabled = false;
            status.Text = "بيتثبّت...";
            try
            {
                var warnings = Program.Install(desktop.Checked, menu.Checked, autostart.Checked);
                status.Text = "✔ اتثبّت Nexus بنجاح";
                if (warnings.Count > 0)
                    MessageBox.Show(string.Join("\n\n", warnings), "Nexus — تنبيه",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (launch.Checked)
                    Process.Start(new ProcessStartInfo(Program.AppExe) { UseShellExecute = true });
                Close();
            }
            catch (Exception ex)
            {
                status.Text = "التثبيت ما كمّلش. جرّب تاني، ولو المشكلة فضلت ابعت لنا نص الخطأ ده:\n" + ex.Message;
                install.Enabled = true;
            }
        };
        var cancel = new Button
        {
            Text = "إلغاء", Width = 120, Height = 46, FlatStyle = FlatStyle.Flat,
            BackColor = Surface, ForeColor = Bone,
            Font = new Font("Segoe UI", 12, FontStyle.Bold), Cursor = Cursors.Hand
        };
        cancel.FlatAppearance.BorderSize = 0;
        cancel.Location = new Point(190, 410);
        cancel.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { title, sub, path, status, install, cancel });
    }
}
