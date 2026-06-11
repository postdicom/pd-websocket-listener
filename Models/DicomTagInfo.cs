namespace pd_websocket_listener.Models;

public class DicomTagInfo
{
    public string InstitutionName { get; set; } = string.Empty;
    public string ReferringPhysicianName { get; set; } = string.Empty;
    public string StationName { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string DimensionOrganizationType { get; set; } = string.Empty;
    public string PixelSpacing { get; set; } = string.Empty;
    public string SpacingBetweenSlices { get; set; } = string.Empty;
    public string AcquisitionDateTime { get; set; } = string.Empty;
}

