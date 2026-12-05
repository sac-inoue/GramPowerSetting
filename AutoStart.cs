using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace GramCooling;

/// <summary>
/// ログオン時の自動起動。requireAdministrator のアプリは HKCU\...\Run では起動されないため、
/// タスクスケジューラに「最高の権限で実行」で登録する。バッテリー駆動中でも起動するよう XML で作る。
/// </summary>
public static class AutoStart
{
    private const string TaskName = "GramCooling";

    /// <summary>
    /// 見張りタスク。常駐プロセスが外から強制終了されて消えていたら起動し直す（10 分ごとと画面ロック解除時）。
    /// 常駐中なら --watchdog で起動したプロセスはすぐ終わる。
    /// </summary>
    private const string WatchdogTaskName = "GramCooling Watchdog";
    public const string WatchdogArg = "--watchdog";

    public static bool IsRegistered() => Schtasks($"/Query /TN \"{TaskName}\"") == 0;

    private static bool IsWatchdogRegistered() => Schtasks($"/Query /TN \"{WatchdogTaskName}\"") == 0;

    public static void Set(bool enable)
    {
        if (!enable)
        {
            if (IsRegistered())
                Run($"/Delete /TN \"{TaskName}\" /F");
            if (IsWatchdogRegistered())
                Run($"/Delete /TN \"{WatchdogTaskName}\" /F");
            return;
        }

        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        Create(TaskName, "gram 冷却モード（タスクトレイ常駐）", "", $"""
            <LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT10S</Delay></LogonTrigger>
            """);
        CreateWatchdog(user);
    }

    /// <summary>自動起動が登録済みで見張りタスクが無ければ足す（見張りタスクの無かった頃に登録した人向け）。</summary>
    public static void EnsureWatchdog()
    {
        if (IsRegistered() && !IsWatchdogRegistered())
        {
            CreateWatchdog(SecurityElement.Escape(WindowsIdentity.GetCurrent().Name));
            Log.Write("見張りタスクを登録");
        }
    }

    private static void CreateWatchdog(string user) =>
        Create(WatchdogTaskName, "gram 冷却モードが消えていたら起動し直す", WatchdogArg, $"""
            <TimeTrigger><Enabled>true</Enabled><StartBoundary>2026-01-01T00:00:00</StartBoundary>
              <Repetition><Interval>PT10M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition></TimeTrigger>
            <SessionStateChangeTrigger><Enabled>true</Enabled><StateChange>SessionUnlock</StateChange><UserId>{user}</UserId></SessionStateChangeTrigger>
            """);

    /// <param name="triggers">Triggers 要素の中身（XML）。</param>
    private static void Create(string name, string description, string arguments, string triggers)
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = Environment.ProcessPath!;
        string args = arguments.Length > 0 ? $"<Arguments>{SecurityElement.Escape(arguments)}</Arguments>" : "";
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>{SecurityElement.Escape(description)}</Description></RegistrationInfo>
              <Triggers>
                {triggers}
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(exe)}</Command>{args}</Exec>
              </Actions>
            </Task>
            """;

        string path = Path.Combine(Path.GetTempPath(), "GramCooling-task.xml");
        File.WriteAllText(path, xml, Encoding.Unicode);
        try
        {
            Run($"/Create /TN \"{name}\" /XML \"{path}\" /F");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Run(string args)
    {
        if (Schtasks(args) != 0)
            throw new InvalidOperationException("schtasks " + args.Split(' ')[0] + " に失敗しました");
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
