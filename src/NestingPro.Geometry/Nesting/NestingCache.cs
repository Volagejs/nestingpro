using System.Collections.Concurrent;
using System.Collections.Immutable;
using Clipper2Lib;
using NestingPro.Core;
using NestingPro.Geometry.Validation;

namespace NestingPro.Geometry.Nesting;

internal readonly record struct RotationKey(int Shape, double Angle);

// All caches belong to one immutable sheet/options/job. No state survives a geometry edit.
internal sealed class NestingCache
{
    private readonly Dictionary<Guid, int> shapes = [];
    private readonly ConcurrentDictionary<Guid, RegionValidation> validations = new();
    private readonly Lazy<RegionValidation> sheetValidation;
    private readonly Lazy<(Footprint Material, Footprint? Voids)> sheetGeometry;
    private readonly BoundedCache<RotationKey, RotatedFootprint> rotations;
    private readonly BoundedCache<(RotationKey Fixed, RotationKey Moving, long Clearance), Paths64> noFits;
    private readonly BoundedCache<(RotationKey Moving, long Clearance), Paths64> innerFits;

    public NestingCache(NestingSheet sheet, IReadOnlyList<NestingPart> parts, TrueShapeOptions options, int capacity,
        CancellationToken token)
    {
        sheetValidation = new(() => GeometryValidator.Validate(sheet.Id, sheet.Material, options.ToleranceMm,
            cancellationToken: token));
        sheetGeometry = new(() => TrueShapeNesting.PrepareSheet(sheet, options,
            new ConfigurationKernel(options.ToleranceMm, options.MaximumConvexPairs, token), token));
        rotations = new(capacity, rotation => Vertices(rotation.Occupied.Paths)
            + (ReferenceEquals(rotation.Collision, rotation.Occupied) ? 0 : Vertices(rotation.Collision.Paths))
            + (rotation.SolidMaterial is null || ReferenceEquals(rotation.SolidMaterial, rotation.Collision)
                ? 0 : Vertices(rotation.SolidMaterial.Paths)));
        noFits = new(capacity, Vertices);
        innerFits = new(capacity, Vertices);

        var unique = new Dictionary<NestingPart, int>(new ShapeComparer(token));
        foreach (NestingPart part in parts)
        {
            token.ThrowIfCancellationRequested();
            if (!unique.TryGetValue(part, out int shape))
            {
                shape = unique.Count;
                unique.Add(part, shape);
            }
            shapes.Add(part.Spec.Id, shape);
        }
    }

    public RegionValidation SheetValidation => sheetValidation.Value;
    public (Footprint Material, Footprint? Voids) Sheet() => sheetGeometry.Value;
    public RegionValidation Validation(Guid id, Func<RegionValidation> build) => validations.GetOrAdd(id, _ => build());
    public RotationKey Key(NestingPart part, double angle) => new(shapes[part.Spec.Id], angle);
    public RotatedFootprint Rotation(NestingPart part, double angle, Func<RotatedFootprint> build) =>
        rotations.Get(Key(part, angle), build);
    public Paths64 NoFit(RotationKey stationary, RotationKey moving, long clearance, Func<Paths64> build) =>
        noFits.Get((stationary, moving, clearance), build);
    public Paths64 InnerFit(RotationKey moving, long clearance, Func<Paths64> build) =>
        innerFits.Get((moving, clearance), build);

    public NestingCacheHits Hits => new(rotations.Hits, noFits.Hits, innerFits.Hits);

    private static long Vertices(Paths64 paths) => paths.Sum(path => (long)path.Count);

    private sealed class ShapeComparer(CancellationToken token) : IEqualityComparer<NestingPart>
    {
        public bool Equals(NestingPart? a, NestingPart? b) => ReferenceEquals(a, b) ||
            (a is not null && b is not null && a.RotationPivot == b.RotationPivot &&
             a.Spec.ApproximationMm == b.Spec.ApproximationMm &&
             a.Spec.Geometry.FillRule == b.Spec.Geometry.FillRule && a.Spec.ToolRadiusMm.Equals(b.Spec.ToolRadiusMm) &&
             Match(a.Spec.Geometry.OuterContours, b.Spec.Geometry.OuterContours) &&
             Match(a.Spec.Geometry.InnerContours, b.Spec.Geometry.InnerContours) &&
             Match(a.Spec.Toolpaths, b.Spec.Toolpaths));

        public int GetHashCode(NestingPart part)
        {
            var hash = new System.HashCode();
            hash.Add(part.RotationPivot);
            hash.Add(part.Spec.ApproximationMm);
            hash.Add(part.Spec.Geometry.FillRule);
            hash.Add(part.Spec.ToolRadiusMm);
            Add(part.Spec.Geometry.OuterContours);
            Add(part.Spec.Geometry.InnerContours);
            Add(part.Spec.Toolpaths);
            return hash.ToHashCode();

            void Add(ImmutableArray<Contour> contours)
            {
                hash.Add(contours.IsDefaultOrEmpty ? 0 : contours.Length);
                if (contours.IsDefaultOrEmpty)
                    return;
                foreach (Contour contour in contours)
                {
                    token.ThrowIfCancellationRequested();
                    hash.Add(contour.IsClosed);
                    hash.Add(contour.Segments.Length);
                    foreach (CurveSegment segment in contour.Segments)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.Add(segment);
                    }
                }
            }
        }

        private bool Match(ImmutableArray<Contour> a, ImmutableArray<Contour> b)
        {
            if (a.IsDefaultOrEmpty || b.IsDefaultOrEmpty)
                return a.IsDefaultOrEmpty && b.IsDefaultOrEmpty;
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (a[i].IsClosed != b[i].IsClosed || a[i].Segments.Length != b[i].Segments.Length)
                    return false;
                for (int j = 0; j < a[i].Segments.Length; j++)
                {
                    token.ThrowIfCancellationRequested();
                    if (a[i].Segments[j] != b[i].Segments[j])
                        return false;
                }
            }
            return true;
        }
    }

    private sealed class BoundedCache<TKey, TValue>(int capacity, Func<TValue, long> weight) where TKey : notnull
    {
        private const long VertexCapacity = 1_000_000;
        private readonly Dictionary<TKey, (TValue Value, long Weight)> entries = [];
        private readonly Queue<TKey> insertionOrder = new();
        private readonly object gate = new();
        private long vertices;
        private long hits;

        public long Hits => Interlocked.Read(ref hits);

        public TValue Get(TKey key, Func<TValue> build)
        {
            if (capacity == 0)
                return build();
            lock (gate)
            {
                if (entries.TryGetValue(key, out var match))
                {
                    Interlocked.Increment(ref hits);
                    return match.Value;
                }
            }

            // Compute outside the lock so independent candidates can run in parallel.
            // A cancelled or failed calculation never publishes a cache entry.
            TValue value = build();
            long size = weight(value);
            if (size > VertexCapacity)
                return value;
            lock (gate)
            {
                if (entries.TryGetValue(key, out var match))
                    return match.Value;
                while (entries.Count == capacity || vertices + size > VertexCapacity)
                {
                    TKey oldest = insertionOrder.Dequeue();
                    vertices -= entries[oldest].Weight;
                    entries.Remove(oldest);
                }
                entries.Add(key, (value, size));
                insertionOrder.Enqueue(key);
                vertices += size;
            }
            return value;
        }
    }
}
