namespace DoujieHub.Core;

public sealed class OptionDef
{
	public string Key { get; set; } = string.Empty;

	public string Page { get; set; } = string.Empty;

	public string Group { get; set; } = string.Empty;

	public string Label { get; set; } = string.Empty;

	public string About { get; set; } = string.Empty;

	public OptionKind Kind { get; set; }

	public string[] Values { get; set; } = new string[0];

	public string[] Labels { get; set; } = new string[0];

	public string Default { get; set; } = string.Empty;

	public string Env { get; set; }

	public string CliFlag { get; set; }

	public bool IsTitleArg { get; set; }

	public GpuScope Scope { get; set; }

	public bool Advanced { get; set; }

	public double? Min { get; set; }

	public double? Max { get; set; }

	public string Unit { get; set; } = string.Empty;

	public string Warn { get; set; }

	public bool IsSettable => !string.IsNullOrEmpty(Env);

	public string Badge => Gpu.ScopeBadge(Scope);
}
