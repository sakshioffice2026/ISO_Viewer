using System.Text.RegularExpressions;

namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Creates line labels and leader-line data for GA views.
    ///
    /// The leader anchor is the middle of the line's longest edge, so it always
    /// touches the pipe. Labels are placed next to the anchor and moved outward
    /// until they no longer overlap other labels.
    ///
    /// numbered = false : label is the CIP line number found in the name.
    /// numbered = true  : label is 1, 2, 3 ... and a legend (number -> full name)
    ///                    is returned for drawing beside the view.
    /// </summary>
    public sealed class AnnotationEngine
    {
        private static readonly Regex LineNumberPattern = new(
            @"CIP-(?:[A-Z]-)?\d+(?:\.\d+)?(?:-[A-Z](?![A-Za-z0-9]))?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public double TextHeight { get; set; } = 3.0;
        public double CharWidthFactor { get; set; } = 0.65;
        public double Padding { get; set; } = 1.0;

        public double[] Distances { get; set; } =
        {
            6.0, 10.0, 15.0, 21.0, 28.0, 36.0, 46.0, 58.0, 72.0, 90.0
        };

        public double TextWidth(string text)
        {
            return text.Length * TextHeight * CharWidthFactor;
        }

        /// <summary>Short drawing label: the CIP line number(s) found in the name.</summary>
        public string DisplayLabel(string name)
        {
            var found = new List<string>();

            foreach (Match match in LineNumberPattern.Matches(name))
            {
                var text = match.Value.ToUpperInvariant();
                if (!found.Contains(text))
                    found.Add(text);
            }

            return found.Count > 0 ? string.Join("/", found) : name;
        }

        /// <summary>Midpoint of the longest edge of one line.</summary>
        public Vec2? FindAnchor(List<ArrangedEdge> edges)
        {
            Vec2? best = null;
            var bestLength = -1.0;

            foreach (var edge in edges)
            {
                var dx = edge.End.X - edge.Start.X;
                var dy = edge.End.Y - edge.Start.Y;
                var length = dx * dx + dy * dy;

                if (length > bestLength)
                {
                    bestLength = length;
                    best = new Vec2(
                        (edge.Start.X + edge.End.X) / 2.0,
                        (edge.Start.Y + edge.End.Y) / 2.0);
                }
            }

            return best;
        }

        public bool BoxesOverlap(LabelBox a, LabelBox b)
        {
            var pad = Padding;

            return !(
                a.MaxX + pad <= b.MinX
                || b.MaxX + pad <= a.MinX
                || a.MaxY + pad <= b.MinY
                || b.MaxY + pad <= a.MinY);
        }

        /// <summary>Eight positions around the anchor, preferred order first.</summary>
        private static List<LabelBox> CandidateBoxes(Vec2 anchor, double width, double height, double distance)
        {
            var ax = anchor.X;
            var ay = anchor.Y;
            var d = distance;

            var origins = new (double X, double Y)[]
            {
                (ax + d, ay + d),                      // up-right
                (ax + d, ay - d - height),             // down-right
                (ax - d - width, ay + d),              // up-left
                (ax - d - width, ay - d - height),     // down-left
                (ax + d, ay - height / 2.0),           // right
                (ax - d - width, ay - height / 2.0),   // left
                (ax - width / 2.0, ay + d),            // up
                (ax - width / 2.0, ay - d - height)    // down
            };

            return origins
                .Select(o => new LabelBox
                {
                    MinX = o.X,
                    MinY = o.Y,
                    MaxX = o.X + width,
                    MaxY = o.Y + height
                })
                .ToList();
        }

        public LabelBox PlaceLabel(Vec2 anchor, string text, List<LabelBox> placed)
        {
            var width = TextWidth(text);
            var height = TextHeight;

            LabelBox? fallback = null;

            foreach (var distance in Distances)
            {
                foreach (var box in CandidateBoxes(anchor, width, height, distance))
                {
                    fallback ??= box;

                    if (!placed.Any(other => BoxesOverlap(box, other)))
                        return box;
                }
            }

            return fallback!;
        }

        public AnnotationResult CreateAnnotations(ArrangedView arrangedView, bool numbered = false)
        {
            var grouped = new Dictionary<string, List<ArrangedEdge>>();

            foreach (var edge in arrangedView.Edges)
            {
                var lineNumber = string.IsNullOrEmpty(edge.LineNumber) ? "UNKNOWN" : edge.LineNumber;

                if (!grouped.TryGetValue(lineNumber, out var list))
                {
                    list = new List<ArrangedEdge>();
                    grouped[lineNumber] = list;
                }

                list.Add(edge);
            }

            var result = new AnnotationResult
            {
                ViewName = string.IsNullOrEmpty(arrangedView.Name) ? "UNKNOWN" : arrangedView.Name,
                TextHeight = TextHeight
            };

            var placed = new List<LabelBox>();
            var index = 0;

            foreach (var lineNumber in grouped.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                index++;

                var anchorOrNull = FindAnchor(grouped[lineNumber]);
                if (anchorOrNull == null)
                    continue;

                var anchor = anchorOrNull.Value;

                string label;
                if (numbered)
                {
                    label = index.ToString();
                    result.Legend.Add((label, lineNumber));
                }
                else
                {
                    label = DisplayLabel(lineNumber);
                }

                var box = PlaceLabel(anchor, label, placed);
                placed.Add(box);

                // leader ends on the label box point nearest to the anchor
                var endX = Math.Min(Math.Max(anchor.X, box.MinX), box.MaxX);
                var endY = Math.Min(Math.Max(anchor.Y, box.MinY), box.MaxY);

                result.Annotations.Add(new Annotation
                {
                    Label = label,
                    Anchor = anchor,
                    LabelPosition = new Vec2(box.MinX, box.MinY),
                    LeaderStart = anchor,
                    LeaderEnd = new Vec2(endX, endY)
                });
            }

            return result;
        }
    }
}