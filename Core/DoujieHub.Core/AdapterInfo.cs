namespace DoujieHub.Core;

public sealed class AdapterInfo
{
	public string Name { get; set; } = string.Empty;

	public uint VendorId { get; set; }

	public ulong DedicatedVram { get; set; }

	public bool IsSoftware { get; set; }

	public GpuVendor Vendor => Gpu.VendorOf(VendorId);

	public string VramText => Fs.HumanBytes((long)DedicatedVram);

	public override string ToString()
	{
		return Name + " (" + Gpu.VendorName(Vendor) + ", " + VramText + ")";
	}
}
