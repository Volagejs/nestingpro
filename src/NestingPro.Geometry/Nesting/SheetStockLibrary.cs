using System.Collections.Immutable;
using System.Text.Json;
using NestingPro.Core;

namespace NestingPro.Geometry.Nesting;

public sealed class StockConflictException(string message) : InvalidOperationException(message);

public sealed class SheetStockLibrary
{
    private static readonly object FileGate = new();
    private readonly object gate = new();
    private readonly string? file;
    private StockSnapshot stock = new(Guid.NewGuid(), 0, []);

    public SheetStockLibrary() { }
    private SheetStockLibrary(string file) => this.file = file;

    /// <summary>Opens or creates a persistent stock library. An in-memory library can be created with the constructor.</summary>
    public static SheetStockLibrary Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var library = new SheetStockLibrary(fullPath);
        lock (FileGate)
        {
            using var lease = library.LockFile();
            try { library.stock = StockFile.Read(fullPath); }
            catch (FileNotFoundException) { StockFile.Write(fullPath, library.stock); }
        }
        return library;
    }

    public StockSnapshot Snapshot() => Access(snapshot => snapshot);

    /// <summary>Registers a new stock item or explicitly replaces the stock item with the same identity.</summary>
    public StockSnapshot Set(StockSheet sheet)
    {
        StockEntry entry = StockGeometry.Inspect(sheet);
        return Access(current =>
        {
            if (current.Entries.Any(other => other.Sheet.Id != sheet.Id &&
                string.Equals(other.Sheet.StockCode, entry.Sheet.StockCode, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Stock codes must be unique within an inventory.", nameof(sheet));
            int index = IndexOf(current, sheet.Id);
            return Save(current, index < 0 ? current.Entries.Add(entry) : current.Entries.SetItem(index, entry));
        });
    }

    public bool Remove(Guid stockId) => Access(current =>
    {
        int index = IndexOf(current, stockId);
        if (index < 0)
            return false;
        Save(current, current.Entries.RemoveAt(index));
        return true;
    });

    /// <summary>Commits an unaltered preview. Stale or replayed previews cannot consume stock.</summary>
    public StockSnapshot Approve(MultiSheetPlan preview, bool acceptPartial = false)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Sheets.IsEmpty)
            throw new InvalidOperationException("A preview with no placements cannot consume stock.");
        if (!preview.Unplaced.IsEmpty && !acceptPartial)
            throw new InvalidOperationException("A partial preview requires explicit approval.");

        return Access(current =>
        {
            if (current.InventoryId != preview.InventoryId || current.Revision != preview.StockRevision)
                throw new StockConflictException("The preview belongs to a different or outdated stock snapshot.");

            var consumption = preview.Sheets.Where(sheet => sheet.StockId.HasValue)
                .GroupBy(sheet => sheet.StockId!.Value).ToDictionary(group => group.Key, group => group.Count());
            var entries = current.Entries.ToBuilder();
            foreach (var (stockId, units) in consumption)
            {
                int index = IndexOf(current, stockId);
                if (index < 0 || entries[index].Sheet.Quantity < units)
                    throw new StockConflictException("The approved sheets are no longer available.");
                StockEntry entry = entries[index];
                entries[index] = entry with { Sheet = entry.Sheet with { Quantity = entry.Sheet.Quantity - units } };
            }

            var codes = entries.Select(entry => entry.Sheet.StockCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ids = entries.Select(entry => entry.Sheet.Id).ToHashSet();
            foreach (GeneratedRemnant remnant in preview.Remnants)
            {
                StockEntry entry = remnant.Entry;
                if (!ids.Add(entry.Sheet.Id) || !codes.Add(entry.Sheet.StockCode))
                    throw new StockConflictException("A generated remnant conflicts with an existing stock identity.");
                entries.Add(entry);
            }
            return Save(current, entries.ToImmutable());
        });
    }

    private T Access<T>(Func<StockSnapshot, T> action)
    {
        lock (file is null ? gate : FileGate)
        {
            using FileStream? lease = file is null ? null : LockFile();
            if (file is not null)
                stock = StockFile.Read(file);
            return action(stock);
        }
    }

    private FileStream LockFile() => new(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private StockSnapshot Save(StockSnapshot current, ImmutableArray<StockEntry> entries)
    {
        var updated = new StockSnapshot(current.InventoryId, checked(current.Revision + 1), entries);
        if (file is not null)
            StockFile.Write(file, updated);
        stock = updated;
        return updated;
    }

    private static int IndexOf(StockSnapshot current, Guid id)
    {
        for (int i = 0; i < current.Entries.Length; i++)
            if (current.Entries[i].Sheet.Id == id)
                return i;
        return -1;
    }

    private static class StockFile
    {
        private const int Format = 1;

        public static StockSnapshot Read(string path)
        {
            using FileStream input = File.OpenRead(path);
            Document document = JsonSerializer.Deserialize<Document>(input)
                ?? throw new InvalidDataException("The stock document is empty.");
            if (document.Version != Format || document.InventoryId == Guid.Empty || document.Revision < 0 || document.Items.IsDefault)
                throw new InvalidDataException("Invalid stock document header or unsupported format.");

            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<Guid>();
            var entries = ImmutableArray.CreateBuilder<StockEntry>(document.Items.Length);
            foreach (Item item in document.Items)
            {
                if (item is null || item.Outer.IsDefault || item.Holes.IsDefault)
                    throw new InvalidDataException("A stock item is missing its boundary lists.");
                StockEntry entry = StockGeometry.Inspect(item.ToSheet());
                if (!ids.Add(entry.Sheet.Id) || !codes.Add(entry.Sheet.StockCode))
                    throw new InvalidDataException("The stock document has duplicate identities or codes.");
                entries.Add(entry);
            }
            return new StockSnapshot(document.InventoryId, document.Revision, entries.MoveToImmutable());
        }

        public static void Write(string path, StockSnapshot snapshot)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var document = new Document(Format, snapshot.InventoryId, snapshot.Revision,
                        snapshot.Entries.Select(entry => Item.From(entry.Sheet)).ToImmutableArray());
                    JsonSerializer.Serialize(output, document);
                    output.Flush(flushToDisk: true);
                }
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        private sealed record Document(int Version, Guid InventoryId, long Revision, ImmutableArray<Item> Items);

        private sealed record Item(Guid Id, string Code, StockSheetKind Kind, int Quantity, StockMaterial? Material,
            double? Grain, Guid? ParentStockId, ContourFillRule FillRule, ImmutableArray<Boundary> Outer,
            ImmutableArray<Boundary> Holes)
        {
            public static Item From(StockSheet sheet) => new(sheet.Id, sheet.StockCode, sheet.Kind, sheet.Quantity,
                sheet.Material, sheet.GrainDegrees, sheet.ParentStockId, sheet.Geometry.FillRule,
                sheet.Geometry.OuterContours.Select(Boundary.From).ToImmutableArray(),
                sheet.Geometry.InnerContours.Select(Boundary.From).ToImmutableArray());

            public StockSheet ToSheet() => new(Id, Code, Kind,
                new PartGeometry(Outer.Select(boundary => boundary.ToContour()).ToImmutableArray(),
                    Holes.Select(boundary => boundary.ToContour()).ToImmutableArray(), FillRule),
                Quantity, Material, Grain, ParentStockId);
        }

        private sealed record Boundary(Guid Id, bool Closed, ImmutableArray<Segment> Segments,
            ImmutableArray<int> ProtectedNodes)
        {
            public static Boundary From(Contour contour) => new(contour.Id, contour.IsClosed,
                contour.Segments.Select(Segment.From).ToImmutableArray(), contour.ProtectedCornerNodes.Order().ToImmutableArray());

            public Contour ToContour() => new(Id, Closed, Segments.Select(segment => segment.ToCurve()), ProtectedNodes.ToImmutableHashSet());
        }

        private sealed record Segment(Coordinate Start, Coordinate End, Coordinate? Control1 = null, Coordinate? Control2 = null)
        {
            public static Segment From(CurveSegment segment) => segment switch
            {
                LineSegment line => new(Coordinate.From(line.Start), Coordinate.From(line.End)),
                CubicBezier cubic => new(Coordinate.From(cubic.Start), Coordinate.From(cubic.End),
                    Coordinate.From(cubic.Control1), Coordinate.From(cubic.Control2)),
                _ => throw new InvalidDataException("Unsupported stock boundary segment.")
            };

            public CurveSegment ToCurve() => (Control1, Control2) switch
            {
                (null, null) => new LineSegment(Start.ToPoint(), End.ToPoint()),
                (Coordinate a, Coordinate b) => new CubicBezier(Start.ToPoint(), a.ToPoint(), b.ToPoint(), End.ToPoint()),
                _ => throw new InvalidDataException("A cubic stock segment requires two control points.")
            };
        }

        private readonly record struct Coordinate(double X, double Y)
        {
            public PointMm ToPoint() => new(X, Y);
            public static Coordinate From(PointMm point) => new(point.X, point.Y);
        }
    }
}
