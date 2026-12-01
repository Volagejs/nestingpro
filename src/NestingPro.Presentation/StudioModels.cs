using System.Collections.Immutable;
using System.Globalization;
using NestingPro.Core;
using NestingPro.Geometry.CornerRelief;
using NestingPro.Geometry.Nesting;

namespace NestingPro.Presentation;

public enum StudioTool { TrueShape, Rectangle, Multiply, SmartDivide, CadTools }
public enum StudioTheme { Light, Dark }
public enum StudioLanguage { English, Turkish }
public enum SmartMode { Physical, Characters, Repair }
public enum CadMethod { DogBoneInner, DogBoneOuter, Extend, TBone, Fillet, InvertedFillet, Chamfer, Kerf, LeadIn, LeadOut }
public enum SearchMode { Off, Time, Count, Both }
public enum PreparationDivide { Off, Physical, Characters }
public enum PreviewRole { Part, Original, Sheet, Container, Guide, Warning }

public sealed record StudioPreset(string Name, double Width = 1490, double Height = 2990, bool UsePage = false,
    double EdgePadding = 10, double Gap = 2, bool AllowInside = true, bool Rotate = true, int Sheets = 1,
    double Tolerance = 0.0005, SearchMode Search = SearchMode.Time, int Seconds = 15, int Count = 1,
    int Copies = 12, bool MaximumCopies = false, int Rows = 3, int Columns = 4, double HorizontalGap = 2,
    double VerticalGap = 2, bool Grid = false, bool Alternate = false,
    CadMethod CadMethod = CadMethod.DogBoneInner, double Size = 2.750, ReliefSizeType? SizeType = null,
    double MinimumAngle = 5, double MaximumAngle = 180, double Clearance = 0, double ExtensionOffset = 0,
    SmartMode Divide = SmartMode.Physical, bool ConvertText = false, double ToolTolerance = 0.01,
    PreparationDivide PrepareDivide = PreparationDivide.Off, bool PrepareRepair = false, bool PrepareCorners = false,
    double LeadInMm = 0, double LeadOutMm = 0, double KerfWidthMm = 0, bool SkipInvalid = false)
{
    public static StudioPreset Default { get; } = new("150x300 krom");
    public static ImmutableArray<StudioPreset> BuiltIn { get; } = [Default, new("Pleksi"), new("Alüminyum"),
        new("Paslanmaz çelik"), new("Ahşap"), new("Folyo"), new("Custom Material"), new("Corner Extension 2.750 mm")];

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || Name.Any(char.IsControl) ||
            !Within(Width, 0.01, 1_000_000) || !Within(Height, 0.01, 1_000_000) ||
            !Within(EdgePadding, 0, 1_000_000) || !Within(Gap, 0, 1_000_000) ||
            !Within(Tolerance, 0.00001, 1) || !Within(ToolTolerance, 0.00001, 1) ||
            !Within(Size, 0.00001, 1_000_000) || !Within(MinimumAngle, 0, 180) ||
            !Within(MaximumAngle, MinimumAngle, 180) || !Within(Clearance, 0, 1_000_000) ||
            !Within(ExtensionOffset, -1_000_000, 1_000_000) ||
            !Within(HorizontalGap, 0, 1_000_000) || !Within(VerticalGap, 0, 1_000_000) ||
            Sheets is < 1 or > 100 || Seconds is < 1 or > 600 || Count is < 1 or > 10000 ||
            Copies is < 1 or > 256 || Rows is < 1 or > 256 || Columns is < 1 or > 256 ||
            !Within(LeadInMm, 0, 1_000_000) || !Within(LeadOutMm, 0, 1_000_000) || !Within(KerfWidthMm, 0, 1_000_000) ||
            !Enum.IsDefined(Search) || !Enum.IsDefined(CadMethod) || !Enum.IsDefined(Divide) || !Enum.IsDefined(PrepareDivide) ||
            SizeType is ReliefSizeType type && !Enum.IsDefined(type))
            throw new ArgumentException("Invalid preset.");
    }

    private static bool Within(double value, double min, double max) => double.IsFinite(value) && value >= min && value <= max;

    public static bool TryNumber(string input, StudioLanguage language, out double value)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(language == StudioLanguage.Turkish ? "tr-TR" : "en-US");
        return (double.TryParse(input, NumberStyles.Float, culture, out value) ||
            double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.TryParse(input, NumberStyles.Float, CultureInfo.GetCultureInfo("tr-TR"), out value)) && double.IsFinite(value);
    }
}

public sealed record WorkspaceSettings(StudioLanguage Language = StudioLanguage.Turkish, StudioTheme Theme = StudioTheme.Dark,
    double Width = 1320, double Height = 820, StudioPreset? LastPreset = null);
public sealed record StudioRequest(StudioTool Tool, StudioPreset Preset, bool Optimize = false,
    string ContainerIds = "", string Relations = "", bool AcceptAppearance = false, string Nodes = "");
public sealed record VectorShape(string Label, ImmutableArray<Contour> Contours, ContourFillRule FillRule,
    PreviewRole Role = PreviewRole.Part, int ColorIndex = 0, Guid? PartId = null);
public sealed record PreviewSheet(string Label, ImmutableArray<VectorShape> Shapes, BoundsMm? Bounds = null);
public sealed record PreviewFrame(ImmutableArray<PreviewSheet> Pages, ImmutableArray<VectorShape> Original,
    ImmutableArray<string> Details, int Placed, int Unplaced, int SheetCount, TimeSpan Elapsed, bool CanApply = false,
    bool Partial = false, object? DocumentPlan = null, int? InputCount = null, int? OuterCount = null, int? HoleCount = null,
    ImmutableArray<SheetLayoutStatistics> Stock = default, int? Evaluations = null, object? Editing = null);

public interface IStudioBackend
{
    bool IsDocument { get; }
    PreviewFrame Calculate(StudioRequest request, CancellationToken cancellationToken);
    int Apply(PreviewFrame frame);
}
