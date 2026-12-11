namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Arranges projected views on a drawing sheet with one common standard scale.
    ///
    ///   +---------+
    ///   |  PLAN   |
    ///   +---------+---------+
    ///   |  FRONT  |  SIDE   |
    ///   +---------+---------+
    /// </summary>
    public sealed class GaLayout
    {
        public const string PlanName = "PLAN";
        public const string FrontName = "FRONT";
        public const string SideName = "SIDE";

        private static readonly double[] StandardScales =
        {
            1, 2, 5, 10, 20, 25, 50, 75, 100, 125, 150, 200,
            250, 300, 400, 500, 750, 1000, 1500, 2000, 5000
        };

        /// <summary>1 model unit = 1 mm (file unit_meters = 0.001).</summary>
        private const double ModelUnitMm = 1.0;

        /// <summary>Sheet mm reserved above the top view for its title.</summary>
        private const double TitleHeight = 10.0;

        public double SheetWidth { get; private set; } = 841.0;
        public double SheetHeight { get; private set; } = 594.0;
        public double Margin { get; set; } = 30.0;
        public double Gap { get; set; } = 35.0;
        public double LegendWidth { get; set; } = 0.0;

        /// <summary>Sheet mm per model unit.</summary>
        public double Scale { get; private set; } = 1.0;

        public double ScaleDenominator { get; private set; } = 1;

        public Dictionary<string, ArrangedView> Layout { get; private set; } = new();

        public void SetSheetSize(double width, double height)
        {
            if (width <= 0 || height <= 0)
                throw new ArgumentException("Invalid sheet dimensions.");

            SheetWidth = width;
            SheetHeight = height;
        }

        // ------------------------------------------------------------------
        public static Bounds2? CalculateBounds(Dictionary<string, ProjectedLine> viewData)
        {
            var any = false;
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            foreach (var line in viewData.Values)
            {
                foreach (var p in line.Vertices)
                {
                    any = true;
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                }
            }

            if (!any)
                return null;

            return new Bounds2
            {
                MinX = minX,
                MinY = minY,
                MaxX = maxX,
                MaxY = maxY
            };
        }

        public static (double Width, double Height) ViewSize(Dictionary<string, ProjectedLine> viewData)
        {
            var bounds = CalculateBounds(viewData);
            if (bounds == null)
                return (0.0, 0.0);

            return (bounds.Width, bounds.Height);
        }

        private double ChooseScale(double needW, double needH, double availW, double availH)
        {
            if (needW <= 0 || needH <= 0)
            {
                ScaleDenominator = 1;
                return ModelUnitMm;
            }

            var fit = Math.Min(availW / needW, availH / needH);
            var requiredN = ModelUnitMm / fit;

            foreach (var n in StandardScales)
            {
                if (n >= requiredN)
                {
                    ScaleDenominator = n;
                    return ModelUnitMm / n;
                }
            }

            ScaleDenominator = StandardScales[^1];
            return ModelUnitMm / ScaleDenominator;
        }

        private static ArrangedView ArrangeView(
            string viewName,
            Dictionary<string, ProjectedLine> viewData,
            ViewArea area,
            double scale)
        {
            var bounds = CalculateBounds(viewData);

            if (bounds == null)
            {
                return new ArrangedView
                {
                    Name = viewName,
                    Edges = new List<ArrangedEdge>(),
                    Bounds = null,
                    Scale = scale,
                    Area = area
                };
            }

            var edges = new List<ArrangedEdge>();

            foreach (var (lineNumber, line) in viewData)
            {
                foreach (var edge in line.Edges)
                {
                    edges.Add(new ArrangedEdge
                    {
                        LineNumber = lineNumber,
                        Start = new Vec2(
                            area.X + (edge.Start.X - bounds.MinX) * scale,
                            area.Y + (edge.Start.Y - bounds.MinY) * scale),
                        End = new Vec2(
                            area.X + (edge.End.X - bounds.MinX) * scale,
                            area.Y + (edge.End.Y - bounds.MinY) * scale)
                    });
                }
            }

            return new ArrangedView
            {
                Name = viewName,
                Edges = edges,
                Scale = scale,
                Bounds = bounds,
                Area = area
            };
        }

        // ------------------------------------------------------------------
        public Dictionary<string, ArrangedView> Generate(
            Dictionary<GaView, Dictionary<string, ProjectedLine>> views)
        {
            views.TryGetValue(GaView.Plan, out var plan);
            views.TryGetValue(GaView.Front, out var front);
            views.TryGetValue(GaView.Side, out var side);

            return Generate(plan, front, side);
        }

        public Dictionary<string, ArrangedView> Generate(
            Dictionary<string, ProjectedLine>? planData,
            Dictionary<string, ProjectedLine>? frontData,
            Dictionary<string, ProjectedLine>? sideData)
        {
            Layout = new Dictionary<string, ArrangedView>();

            planData ??= new Dictionary<string, ProjectedLine>();
            frontData ??= new Dictionary<string, ProjectedLine>();
            sideData ??= new Dictionary<string, ProjectedLine>();

            var usableWidth = SheetWidth - 2 * Margin;
            var usableHeight = SheetHeight - 2 * Margin;

            var (planW, planH) = ViewSize(planData);
            var (frontW, frontH) = ViewSize(frontData);
            var (sideW, sideH) = ViewSize(sideData);

            // one common scale for all three views
            var leftW = Math.Max(planW, frontW);

            var needW = leftW + sideW;
            var needH = planH + Math.Max(frontH, sideH);

            var availW = usableWidth - Gap - LegendWidth;
            var availH = usableHeight - Gap - TitleHeight;

            var scale = ChooseScale(needW, needH, availW, availH);
            Scale = scale;

            var planTop = SheetHeight - Margin - TitleHeight;
            var planY = planTop - planH * scale;

            var frontTop = planY - Gap;
            var frontY = frontTop - frontH * scale;
            var sideY = frontTop - sideH * scale;

            var sideX = Margin + leftW * scale + Gap;

            var planArea = new ViewArea
            {
                X = Margin,
                Y = planY,
                Width = planW * scale,
                Height = planH * scale
            };

            var frontArea = new ViewArea
            {
                X = Margin,
                Y = frontY,
                Width = frontW * scale,
                Height = frontH * scale
            };

            var sideArea = new ViewArea
            {
                X = sideX,
                Y = sideY,
                Width = sideW * scale,
                Height = sideH * scale
            };

            Layout[PlanName] = ArrangeView(PlanName, planData, planArea, scale);
            Layout[FrontName] = ArrangeView(FrontName, frontData, frontArea, scale);
            Layout[SideName] = ArrangeView(SideName, sideData, sideArea, scale);

            return Layout;
        }
    }
}