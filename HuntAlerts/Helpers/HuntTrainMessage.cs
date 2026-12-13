using System;
using System.Numerics;

namespace HuntAlerts.Helpers;

public class HuntTrainMessage(string message, string huntType, string huntKind, string huntWorld,
    string currentworldName, string currentregionName, string huntregionName, string posted_Time,
    long postedEpoch, string startLocation, uint startLocationAetheryteId, string startZone, int instance,
    bool openmaponArrival, bool lifestreamEnabled, string creatureName = "",
    uint currentRegionRowId = 0, uint huntRegionRowId = 0,
    uint startTerritoryTypeId = 0, Vector2 mapLocation = new(), string messageId = "")
{
    public string Message = message;
    public string huntType = huntType;
    public string huntKind = huntKind;
    public string huntWorld = huntWorld;
    public string currentworldName = currentworldName;
    public string currentregionName = currentregionName;
    public string huntregionName = huntregionName;
    public string Posted_Time = posted_Time;
    public long PostedEpoch = postedEpoch;
    public string startLocation = startLocation;
    public uint startLocationAetheryteId = startLocationAetheryteId;
    public string startZone = startZone;
    public int instance = instance;
    public string locationCoords => $"{mapLocationX}, {mapLocationY}";
    public bool openmaponArrival = openmaponArrival;
    public bool lifestreamEnabled = lifestreamEnabled;
    public string creatureName = creatureName ?? "";
    public uint currentRegionRowId = currentRegionRowId;
    public uint huntRegionRowId = huntRegionRowId;
    public uint startTerritoryTypeId = startTerritoryTypeId;
    public Vector2 mapLocation = mapLocation;
    public float mapLocationX => mapLocation.X;
    public float mapLocationY => mapLocation.Y;
    public string MessageId = messageId;
    public System.Collections.Generic.List<string>? Images;
    public bool IsBozja => huntType == "bozja";
}

public record struct HuntAlertMessage(
    string Message,
    string HuntType,
    string HuntKind,
    uint HuntWorldId,
    uint CurrentWorldId,
    uint CurrentWorldRegionGroupId,
    uint HuntWorldRegionGroupId,
    DateTimeOffset PostedTime,
    long PostedEpoch,
    uint StartingAetheryteId,
    uint StartingTerritoryTypeId,
    int Instance,
    Vector2? MapLocationCoords,
    uint? creatureNameId,
    string MessageId
);

public record BozjaAlertMessage(
    string Label,                                  
    System.Collections.Generic.List<string> RoleIds,
    string Message,                                 
    string Source,                                  
    string Author,
    long PostedEpoch,
    System.Collections.Generic.List<string> Images,
    string MessageId
);

public record SRankDeathMessage(
    string World,
    uint HuntWorldId,
    string CreatureName,
    uint? CreatureNameId,
    int Instance,
    long DeathEpoch,
    string MessageId
);
