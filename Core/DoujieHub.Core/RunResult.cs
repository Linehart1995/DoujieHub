namespace DoujieHub.Core;

public sealed class RunResult
{
	public int ExitCode { get; set; }

	public bool Cancelled { get; set; }

	public string LogFile { get; set; } = string.Empty;

	public string CrashLog { get; set; }
}
