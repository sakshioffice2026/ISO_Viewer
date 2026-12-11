using System.Globalization;

namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Splits piping geometry into elevation levels so that each level can be
    /// drawn as its own plan view.
    ///
    /// Two modes:
    ///  * MANUAL: cutElevationsM = [2.5, 3.1] gives 3 levels (below 2.5, 2.5-3.1, above 3.1)
    ///  * AUTO  : clusters of long horizontal pipe separated by minGapM.
    ///
    /// Vertical edges are never drawn in a level plan. Each other edge goes to the
    /// level band that contains its middle point.
    /// </summary>
    public sealed class LevelEngine
    {
        private readonly List<double> _cutElevationsM;
        private readonly double _minGapM;
        private readonly double _binM;
        private readonly double _minWeightFraction;
        private readonly double _verticalRatio;
        private readonly double _minEdgeM;

        private double[]? _hist;
        private double _histZMin;
        private double _binUnits = 1.0;

        public List<ElevationLevel> Levels { get; private set; } = new();

        public LevelEngine(
            IEnumerable<double>? cutElevationsM = null,
            double minGapM = 0.6,
            double binM = 0.05,
            double minWeightFraction = 0.01,
            double verticalRatio = 0.9,
            double minEdgeM = 0.5)
        {
            _cutElevationsM = cutElevationsM == null
                ? new List<double>()
                : cutElevationsM.OrderBy(c => c).ToList();

            _minGapM = minGapM;
            _binM = binM;
            _minWeightFraction = minWeightFraction;
            _verticalRatio = verticalRatio;
            _minEdgeM = minEdgeM;
        }

        private sealed class LineData
        {
            public List<Vec3> Vertices = new();
            public List<(int A, int B)> Edges = new();
            public double[] MidZ = Array.Empty<double>();
            public bool[] NotVertical = Array.Empty<bool>();
        }

        // ------------------------------------------------------------------
        public List<ElevationLevel> Split(
            Dictionary<string, LineGeometry> lineGeometry,
            double unitMeters = 0.001)
        {
            Levels = new List<ElevationLevel>();
            _hist = null;

            var perLine = new Dictionary<string, LineData>();
            var histZ = new List<double>();
            var histW = new List<double>();

            var minEdgeUnits = _minEdgeM / unitMeters;

            foreach (var (name, data) in lineGeometry)
            {
                if (data.Vertices.Count == 0 || data.Edges.Count == 0)
                    continue;

                var count = data.Edges.Count;
                var midZ = new double[count];
                var notVertical = new bool[count];

                for (var i = 0; i < count; i++)
                {
                    var (ia, ib) = data.Edges[i];
                    var a = data.Vertices[ia];
                    var b = data.Vertices[ib];

                    var delta = b - a;
                    var length = delta.Length;
                    var dz = Math.Abs(delta.Z);
                    var safeLength = Math.Max(length, 1e-12);

                    notVertical[i] = dz < _verticalRatio * safeLength;
                    midZ[i] = (a.Z + b.Z) / 2.0;

                    var horizontal = dz < 0.05 * safeLength && length >= minEdgeUnits;
                    if (horizontal)
                    {
                        histZ.Add(midZ[i]);
                        histW.Add(length);
                    }
                }

                perLine[name] = new LineData
                {
                    Vertices = data.Vertices,
                    Edges = data.Edges,
                    MidZ = midZ,
                    NotVertical = notVertical
                };
            }

            if (perLine.Count == 0)
                return Levels;

            var hasHist = histZ.Count > 0 && histW.Sum() > 0;

            if (hasHist)
            {
                var binUnits = _binM / unitMeters;
                var zMin = histZ.Min();

                var indices = new int[histZ.Count];
                var maxIndex = 0;

                for (var i = 0; i < histZ.Count; i++)
                {
                    indices[i] = (int)Math.Floor((histZ[i] - zMin) / binUnits);
                    if (indices[i] > maxIndex)
                        maxIndex = indices[i];
                }

                var hist = new double[maxIndex + 1];
                for (var i = 0; i < indices.Length; i++)
                    hist[indices[i]] += histW[i];

                _hist = hist;
                _histZMin = zMin;
                _binUnits = binUnits;
            }

            double[] boundaries;

            if (_cutElevationsM.Count > 0)
            {
                boundaries = MakeManualLevels(unitMeters);
            }
            else
            {
                if (!hasHist)
                    return Levels;

                boundaries = MakeAutoLevels(unitMeters);
            }

            if (Levels.Count == 0)
                return Levels;

            // ---- assign edges to levels -------------------------------------
            foreach (var (name, data) in perLine)
            {
                var band = new int[data.MidZ.Length];
                for (var i = 0; i < band.Length; i++)
                    band[i] = UpperBound(boundaries, data.MidZ[i]);

                for (var levelIndex = 0; levelIndex < Levels.Count; levelIndex++)
                {
                    var level = Levels[levelIndex];

                    var chosen = new List<(int A, int B)>();
                    for (var i = 0; i < band.Length; i++)
                    {
                        if (band[i] == levelIndex && data.NotVertical[i])
                            chosen.Add(data.Edges[i]);
                    }

                    if (chosen.Count == 0)
                        continue;

                    var usedFlags = new bool[data.Vertices.Count];
                    foreach (var (a, b) in chosen)
                    {
                        usedFlags[a] = true;
                        usedFlags[b] = true;
                    }

                    var remap = new int[data.Vertices.Count];
                    var newVertices = new List<Vec3>();

                    for (var i = 0; i < usedFlags.Length; i++)
                    {
                        if (!usedFlags[i])
                        {
                            remap[i] = -1;
                            continue;
                        }

                        remap[i] = newVertices.Count;
                        newVertices.Add(data.Vertices[i]);
                    }

                    var newEdges = new List<(int A, int B)>(chosen.Count);
                    foreach (var (a, b) in chosen)
                        newEdges.Add((remap[a], remap[b]));

                    level.Geometry[name] = new LineGeometry
                    {
                        LineNumber = name,
                        Vertices = newVertices,
                        Edges = newEdges
                    };

                    level.EdgeCount += newEdges.Count;
                }
            }

            return Levels;
        }

        // ------------------------------------------------------------------
        private static int UpperBound(double[] sorted, double value)
        {
            var lo = 0;
            var hi = sorted.Length;

            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (sorted[mid] <= value)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo;
        }

        private static string F2(double value)
        {
            return value.ToString("F2", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        private double[] MakeManualLevels(double unitMeters)
        {
            var cuts = _cutElevationsM;

            for (var i = 0; i <= cuts.Count; i++)
            {
                double? lo = i == 0 ? null : cuts[i - 1];
                double? hi = i == cuts.Count ? null : cuts[i];

                string label;
                double elev;

                if (lo == null)
                {
                    label = "BELOW EL +" + F2(hi!.Value) + " m";
                    elev = hi.Value;
                }
                else if (hi == null)
                {
                    label = "ABOVE EL +" + F2(lo.Value) + " m";
                    elev = lo.Value;
                }
                else
                {
                    label = "EL +" + F2(lo.Value) + " TO +" + F2(hi.Value) + " m";
                    elev = (lo.Value + hi.Value) / 2.0;
                }

                Levels.Add(new ElevationLevel
                {
                    Name = "LEVEL " + (i + 1),
                    Label = label,
                    Elevation = elev / unitMeters,
                    ElevationM = elev,
                    BandLo = lo == null ? double.NegativeInfinity : lo.Value / unitMeters,
                    BandHi = hi == null ? double.PositiveInfinity : hi.Value / unitMeters
                });
            }

            return cuts.Select(c => c / unitMeters).ToArray();
        }

        // ------------------------------------------------------------------
        private double[] MakeAutoLevels(double unitMeters)
        {
            var hist = _hist!;
            var zMin = _histZMin;
            var binUnits = _binUnits;

            var gapBins = Math.Max((int)Math.Round(_minGapM / _binM), 1);

            var occupied = new List<int>();
            for (var i = 0; i < hist.Length; i++)
            {
                if (hist[i] > 0)
                    occupied.Add(i);
            }

            var clusters = new List<(int First, int Last)>();
            var start = occupied[0];
            var prev = occupied[0];

            for (var k = 1; k < occupied.Count; k++)
            {
                var b = occupied[k];
                if (b - prev > gapBins)
                {
                    clusters.Add((start, prev));
                    start = b;
                }
                prev = b;
            }

            clusters.Add((start, prev));

            var totalWeight = hist.Sum();
            var kept = new List<(double ZLo, double ZHi, double Elevation)>();

            foreach (var (first, last) in clusters)
            {
                double weight = 0;
                double weighted = 0;

                for (var b = first; b <= last; b++)
                {
                    weight += hist[b];
                    weighted += hist[b] * (b + 0.5);
                }

                if (weight < _minWeightFraction * totalWeight)
                    continue;

                var centre = (weighted / weight) * binUnits + zMin;

                kept.Add((
                    zMin + first * binUnits,
                    zMin + (last + 1) * binUnits,
                    centre));
            }

            if (kept.Count == 0)
                return Array.Empty<double>();

            kept = kept.OrderBy(c => c.Elevation).ToList();

            var boundaries = new double[kept.Count - 1];
            for (var i = 0; i < boundaries.Length; i++)
                boundaries[i] = (kept[i].ZHi + kept[i + 1].ZLo) / 2.0;

            for (var number = 1; number <= kept.Count; number++)
            {
                var info = kept[number - 1];

                Levels.Add(new ElevationLevel
                {
                    Name = "LEVEL " + number,
                    Label = "EL +" + F2(info.Elevation * unitMeters) + " m",
                    Elevation = info.Elevation,
                    ElevationM = info.Elevation * unitMeters,
                    BandLo = number == 1 ? double.NegativeInfinity : boundaries[number - 2],
                    BandHi = number == kept.Count ? double.PositiveInfinity : boundaries[number - 1]
                });
            }

            return boundaries;
        }
    }
}