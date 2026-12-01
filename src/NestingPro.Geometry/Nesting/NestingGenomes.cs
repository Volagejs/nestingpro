using Clipper2Lib;

namespace NestingPro.Geometry.Nesting;

internal enum GenomeKind { Baseline, MultiStart, Genetic, Local }
internal sealed record Genome(int[] Order, int[] Angles, GenomeKind Kind);

internal readonly record struct ShapeMeasures(double BoundsArea, double Area, long Width, long Height,
    double Perimeter, int Vertices)
{
    public static ShapeMeasures From(Footprint footprint, CancellationToken token)
    {
        int vertices = 0;
        double perimeter = 0;
        Int128 twiceArea = 0;
        foreach (Path64 ring in footprint.Paths)
        {
            twiceArea += PolygonGrid.SignedTwiceArea(ring);
            vertices += ring.Count;
            for (int i = 0; i < ring.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                Point64 a = ring[i], b = ring[(i + 1) % ring.Count];
                perimeter += double.Hypot(b.X - a.X, b.Y - a.Y);
            }
        }

        long width = footprint.Bounds.Right - footprint.Bounds.Left;
        long height = footprint.Bounds.Top - footprint.Bounds.Bottom;
        return new((double)width * height, (double)twiceArea / 2, width, height, perimeter, vertices);
    }
}

internal sealed class NestingGenomes
{
    private const int PopulationSize = 12;
    private readonly IReadOnlyList<NestingPart> parts;
    private readonly double[][] angles;
    private readonly int[] rotate;
    private readonly CancellationToken token;
    private readonly Random random;
    private readonly int[] original;
    private readonly List<Evaluation> population = [];
    private Queue<Genome>? starts;
    private long generationStep, localStep, rotationStep;

    public NestingGenomes(IReadOnlyList<NestingPart> parts, double[][] angles, int seed, CancellationToken token)
    {
        this.parts = parts;
        this.angles = angles;
        this.token = token;
        random = new Random(seed);
        original = Enumerable.Range(0, parts.Count).ToArray();
        rotate = original.Where(index => angles[index].Length > 1).ToArray();
    }

    public Genome Baseline() => new(original, AutomaticAngles(), GenomeKind.Baseline);

    public Genome Next(Func<NestingPart, ShapeMeasures> measure)
    {
        starts ??= CreateStarts(measure);
        if (starts.TryDequeue(out Genome? next))
            return next;

        if (population.Count == 0)
            return RandomStart(GenomeKind.MultiStart);
        return generationStep++ % 3 == 2 ? LocalSearch(population[0]) : Breed();
    }

    public void Retain(Evaluation candidate)
    {
        int insert = 0;
        while (insert < population.Count && population[insert].Fitness.CompareTo(candidate.Fitness) <= 0)
            insert++;

        if (insert == PopulationSize || population.Any(other =>
            candidate.Genome.Order.AsSpan().SequenceEqual(other.Genome.Order) &&
            candidate.Genome.Angles.AsSpan().SequenceEqual(other.Genome.Angles)))
            return;
        population.Insert(insert, candidate);
        if (population.Count > PopulationSize)
            population.RemoveAt(PopulationSize);
    }

    private Queue<Genome> CreateStarts(Func<NestingPart, ShapeMeasures> measure)
    {
        var initial = new Queue<Genome>();
        var measures = new ShapeMeasures[parts.Count];
        for (int i = 0; i < measures.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            measures[i] = measure(parts[i]);
        }

        Add(original.OrderByDescending(i => measures[i].BoundsArea));
        Add(original.OrderBy(i => measures[i].BoundsArea));
        Add(original.OrderByDescending(i => measures[i].Area));
        Add(original.OrderBy(i => measures[i].Area));
        Add(original.OrderByDescending(i => measures[i].Width));
        Add(original.OrderByDescending(i => measures[i].Height));
        Add(original.OrderByDescending(i => measures[i].Perimeter));
        Add(original.OrderByDescending(i => measures[i].Vertices));
        initial.Enqueue(RandomStart(GenomeKind.MultiStart));
        return initial;

        void Add(IEnumerable<int> order)
        {
            token.ThrowIfCancellationRequested();
            int[] sorted = order.ToArray();
            if (sorted.AsSpan().SequenceEqual(original) ||
                initial.Any(genome => sorted.AsSpan().SequenceEqual(genome.Order)))
                return;
            initial.Enqueue(new Genome(sorted, AutomaticAngles(), GenomeKind.MultiStart));
        }
    }

    private Genome RandomStart(GenomeKind kind)
    {
        int[] order = (int[])original.Clone();
        random.Shuffle(order);
        int[] choices = AutomaticAngles();
        foreach (int part in rotate)
        {
            token.ThrowIfCancellationRequested();
            choices[part] = random.Next(-1, angles[part].Length);
        }
        return new Genome(order, choices, kind);
    }

    private Genome Breed()
    {
        Genome first = Tournament(), second = Tournament();
        int[] order = Cross(first.Order, second.Order);
        int[] choices = new int[parts.Count];
        foreach (int part in original)
        {
            token.ThrowIfCancellationRequested();
            choices[part] = random.Next(2) == 0 ? first.Angles[part] : second.Angles[part];
        }
        if (order.Length > 1)
        {
            int from = random.Next(order.Length);
            int to = random.Next(order.Length - 1);
            Move(order, from, to < from ? to : to + 1);
        }
        if (rotate.Length > 0)
        {
            int part = rotate[random.Next(rotate.Length)];
            int next = random.Next(-1, angles[part].Length - 1);
            choices[part] = next < choices[part] ? next : next + 1;
        }
        return new Genome(order, choices, GenomeKind.Genetic);
    }

    private Genome Tournament()
    {
        int best = random.Next(population.Count);
        for (int i = 0; i < 2; i++)
            best = Math.Min(best, random.Next(population.Count));
        return population[best].Genome;
    }

    private int[] Cross(int[] first, int[] second)
    {
        if (first.Length < 2)
            return (int[])first.Clone();

        // Ordered crossover copies a segment from one parent and uses the other
        // parent's relative order for the remaining part identities.
        int start = random.Next(first.Length);
        int end = random.Next(start, first.Length);
        var child = new int[first.Length];
        var kept = new bool[first.Length];
        for (int i = start; i <= end; i++)
        {
            token.ThrowIfCancellationRequested();
            child[i] = first[i];
            kept[first[i]] = true;
        }
        int destination = (end + 1) % child.Length;
        for (int i = 0; i < child.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            int parent = second[(end + 1 + i) % child.Length];
            if (kept[parent])
                continue;
            child[destination] = parent;
            destination = (destination + 1) % child.Length;
        }
        return child;
    }

    private Genome LocalSearch(Evaluation elite)
    {
        int[] order = (int[])elite.Genome.Order.Clone();
        int[] choices = (int[])elite.Genome.Angles.Clone();
        long step = localStep++;
        if (rotate.Length > 0 && (step % 3 == 0 || order.Length < 2))
        {
            long slot = rotationStep++;
            int part = rotate[(int)(slot % rotate.Length)];
            int alternatives = angles[part].Length;
            int next = (int)(slot / rotate.Length % alternatives);
            choices[part] = next == choices[part] ? (next + 1) % alternatives : next;
        }
        else if (order.Length > 1)
        {
            if (step % 3 == 1 && !elite.Layout.Unplaced.IsEmpty)
            {
                var waiting = elite.Layout.Unplaced[(int)(step % elite.Layout.Unplaced.Length)].PartId;
                int position = Array.FindIndex(order, index => parts[index].Spec.Id == waiting);
                if (position > 0)
                    Move(order, position, 0);
                else
                    Move(order, 0, (int)(step % (order.Length - 1)) + 1);
            }
            else
            {
                int adjacent = (int)(step % (order.Length - 1));
                (order[adjacent], order[adjacent + 1]) = (order[adjacent + 1], order[adjacent]);
            }
        }
        return new Genome(order, choices, GenomeKind.Local);
    }

    private int[] AutomaticAngles()
    {
        var result = new int[parts.Count];
        Array.Fill(result, -1);
        return result;
    }

    private static void Move(int[] order, int from, int to)
    {
        int part = order[from];
        if (from < to)
            Array.Copy(order, from + 1, order, from, to - from);
        else
            Array.Copy(order, to, order, to + 1, from - to);
        order[to] = part;
    }
}
