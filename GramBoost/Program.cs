using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using GramCooling;

namespace GramBoost;

/// <summary>
/// クリックすると冷却モードを「高」、省エネ機能を OFF にして終わるアプリ。
///
/// 冷却モードの変更には管理者権限が要るが、毎回 UAC を出さないよう、タスクスケジューラに
/// 「最高の権限で実行」のタスク (GramBoost) を登録し、通常の起動ではそのタスクを動かす。
/// 初回だけ UAC で権限を上げて、タスクとデスクトップのショートカットを作る。
///
/// GramCooling が常駐していれば、ユーザーの選択として request.json で伝える
/// （GramCooling はその値を覚え、ブースト中ならブーストをやめる）。
/// </summary>
static class Program
{
    private const string TaskName = "GramBoost";
    private const string RunArg = "--run";
    private const string InstallArg = "--install";
    private const string ShortcutName = "ブースト（高・省エネOFF）.lnk";

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (!IsAdministrator())
        {
            // 通常の起動: 登録済みのタスクで管理者権限の処理を動かす（UAC なし）
            if (Schtasks($"/Run /TN \"{TaskName}\"") == 0)
                return 0;
            // 初回: UAC で権限を上げてタスクとショートカットを作る
            try
            {
                Process.Start(new ProcessStartInfo(Environment.ProcessPath!, InstallArg) { UseShellExecute = true, Verb = "runas" });
            }
            catch (Win32Exception)
            {
                // UAC で「いいえ」が選ばれた
            }
            return 0;
        }

        string? installError = null;
        if (args.Contains(InstallArg) || Schtasks($"/Query /TN \"{TaskName}\"") != 0)
        {
            try
            {
                RegisterTask();
                CreateDesktopShortcut();
                Log.Write("GramBoost: タスクとデスクトップのショートカットを作成");
            }
            catch (Exception ex)
            {
                installError = ex.Message;
                Log.Write("GramBoost: 準備に失敗: " + ex.Message);
            }
        }

        string message;
        bool ok;
        try
        {
            Apply();
            message = "冷却モード 高 / 省エネ機能 OFF";
            ok = installError is null;
            if (installError is not null)
                message += "\n（ショートカットの準備に失敗: " + installError + "）";
        }
        catch (Exception ex)
        {
            message = "切り替えに失敗しました\n" + ex.Message;
            ok = false;
            Log.Write("GramBoost: 失敗: " + ex.Message);
        }
        Application.Run(new Toast(message, ok));
        return ok ? 0 : 1;
    }

    /// <summary>冷却モードを高、省エネ機能を OFF にする。</summary>
    private static void Apply()
    {
        // 先に GramCooling へ伝えておく（ブースト終了で元に戻されないように）
        new UserRequest { Cooling = LgCooling.Mode.High, Saver = false }.Write();

        // 「高」なので、そのまま BIOS にも保持する（電源断のあとも高で立ち上がる）
        LgCooling.Set(LgCooling.Mode.High, keepAfterReboot: true);

        // すぐ終わるプロセスなので、固まることのある片付けは省いて設定ハンドラを直接使う
        EnergySaver.SkipCleanup = true;
        EnergySaverState.Start();
        if (EnergySaverState.WaitIsOn(TimeSpan.FromSeconds(3)) is not null)
            EnergySaverState.SetVerified(false, EnergySaver.Set);
        EnergySaverState.Stop();

        Log.Write("GramBoost: 冷却モード=High, 省エネ=OFF に切り替え");
    }

    private static bool IsAdministrator() =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>トリガーなし（手動実行のみ）、最高の権限で実行するタスクを登録する。</summary>
    private static void RegisterTask()
    {
        string user = WindowsIdentity.GetCurrent().Name;
        string exe = Environment.ProcessPath!;
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>GramBoost: 冷却モード高・省エネ機能 OFF に切り替える</Description></RegistrationInfo>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{RunArg}</Arguments></Exec>
              </Actions>
            </Task>
            """;
        string path = Path.Combine(Path.GetTempPath(), "GramBoost-task.xml");
        File.WriteAllText(path, xml, Encoding.Unicode);
        try
        {
            if (Schtasks($"/Create /TN \"{TaskName}\" /XML \"{path}\" /F") != 0)
                throw new InvalidOperationException("タスクを登録できませんでした");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void CreateDesktopShortcut()
    {
        string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell が使えません");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(lnk);
        shortcut.TargetPath = Environment.ProcessPath!;
        shortcut.WorkingDirectory = AppContext.BaseDirectory;
        shortcut.IconLocation = Environment.ProcessPath! + ",0";
        shortcut.Description = "冷却モードを高、省エネ機能を OFF にする";
        shortcut.Save();
    }

    private static int Schtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
    }
}
