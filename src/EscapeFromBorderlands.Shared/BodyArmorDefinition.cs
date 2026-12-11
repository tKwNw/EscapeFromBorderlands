using System;

namespace EscapeFromBorderlands.Shared;

// Stable IDs follow the reviewed LA planning identifiers; removed designs are not defined.
internal enum ArmorEffect
{
    None = 0,
    HoneycombHeart = 1, // LA01-1
    HexBattery = 2, // LA01-2
    SixIsTooMuch = 3, // LA01-3
    DeadSector = 4, // LA02-1
    Checksum = 5, // LA02-2
    RestorePoint = 6, // LA02-3
    WildGrowth = 7, // LA03-1
    BrambleCoat = 8, // LA03-2
    RootSystem = 9, // LA03-3
    Coalheart = 10, // LA04-1
    RedRibbon = 11, // LA04-2
    NaughtyList = 12, // LA04-3
    MallCop = 13, // LA05-1
    ClosingTime = 14, // LA05-2
    DistrictManager = 15, // LA05-3
    MuseumPiece = 16, // LA06-1
    OldHabits = 17, // LA06-2
    RustEater = 18, // LA06-3
    FrontlineStandard = 19, // LA07-1
    SutureStandard = 20, // LA07-2
    GravityWell = 22, // LA08-1
    StoneStep = 23, // LA08-2
    WalkingSiege = 25, // LA09-1
    JuggernautArmor = 26, // LA09-2
    TerminalMomentum = 27, // LA09-3
    PorcelainPromise = 28, // LA10-1
    KintsugiEngine = 29, // LA10-2
    CeramicVengeance = 30, // LA10-3
    SpareHeartbeat = 31, // LA11-1
    PocketParamedic = 32, // LA11-2
    ReadyForAnything = 33, // LA11-3
    Greenhouse = 34, // LA12-1
    BadWeather = 35, // LA12-2
    SecondSkin = 36, // LA12-3
    UnderNewManagement = 37, // LA13-1
    PaperTiger = 38, // LA13-2
    WhiteScar = 39, // LA13-3
    CocoonProtocol = 41, // LA14-2
    ExoSkeleton = 42, // LA14-3
    RightofReply = 43, // LA15-1
    PressPass = 44, // LA15-2
    LiveFeed = 45, // LA15-3
    TwoTimeSurvivor = 46, // LA16-1
    AdrenalineJunkie = 47, // LA16-2
    RedRoomReversal = 48, // LA16-3
    UberCharge = 49, // LA17-1
    GuardShift = 50, // LA17-2
    MutualDisagreement = 51, // LA17-3
    RedoubtPrime = 52, // LA18-1
    SiegeBattery = 53, // LA18-2
    GrudgeMatch = 54, // LA18-3
    Timberheart = 55, // LA19-1
    SapPressure = 56, // LA19-2
    Heartwood = 57, // LA19-3
    BombShelter = 58, // LA20-1
    ZhonyasBodyarmor = 59, // LA20-2
    LeadFurnace = 60, // LA20-3
    Nightglass = 61, // LA21-1
    BlackCurrent = 62, // LA21-2
    VanishingPoint = 63, // LA21-3
    PatchworkSaint = 64, // LA22-1
    MirrorMirror = 65, // LA22-2
    Switchplate = 66, // LA22-3
    CoyoteEngine = 67, // LA23-1
    DesertBloom = 68, // LA23-2
    Sunshield = 69, // LA23-3
    MarchingFortress = 70, // LA24-1
    KillSwitch = 71, // LA24-2
    DebtCollectorPlate = 74, // LA25-2
    TriageTrigger = 75, // LA25-3
    Breachheart = 76, // LA26-1
    RedlineReactor = 77, // LA26-2
    ReloadReprisal = 78, // LA26-3
    AtlasFrame = 79, // LA27-1
    LastBastion = 80, // LA27-2
    IronCommunion = 81, // LA27-3
    BloodRunner = 82, // LA28-1
    CounterweightDrive = 83, // LA28-2
    ObsidianPact = 85, // LA29-1
    BlackDiamond = 86, // LA29-2
    NoU = 87, // LA29-3
    SandcastleSovereign = 88, // LA30-1
    HeatMirage = 89, // LA30-2
    ScorchedEarth = 90, // LA30-3
    EvergreenOath = 91, // LA31-1
    BlueSanctuary = 94, // LA32-1
    MercyProtocol = 95, // LA32-2
    StormCell = 97, // LA33-1
    LightningReflex = 98, // LA33-2
    ThunderclapVest = 99, // LA33-3
    WorldbreakerFrame = 101, // LA34-2
    RagnorokCalls = 102, // LA34-3
    MidnightRepairman = 103, // LA35-1
    BlackLedger = 104, // LA35-2
    GraveyardShift = 105, // LA35-3
    MarchofIron = 106, // LA36-1
    HardResetPlate = 107, // LA36-2
    TagillasBane = 108, // LA36-3
    CarbonCrucible = 109, // LA37-1
    HardBargain = 110, // LA37-2
    ChangeOfHeart = 111, // LA37-3
    BudgetMiracle = 112, // LA38-1
    SkinofYourTeeth = 114, // LA38-3
    FinalRound = 115, // LA39-1
    HyperCarry = 116, // LA39-2
    OvertimeArmor = 117, // LA39-3
}

internal sealed class BodyArmorDefinition
{
    public int Code
    {
        get; set;
    }
    public float Duration
    {
        get; set;
    }
    public float Cooldown
    {
        get; set;
    }
    public bool HumanOnly
    {
        get; set;
    }
    public bool Manual
    {
        get; set;
    }
    public bool Movement
    {
        get; set;
    }
    public bool Medical
    {
        get; set;
    }
    public bool Timed
    {
        get; set;
    }
    public float MovementPenalty
    {
        get; set;
    }
    public float ErgonomicPenalty
    {
        get; set;
    }
    public float TurningPenalty
    {
        get; set;
    }
}
