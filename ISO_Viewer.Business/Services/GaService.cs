using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ISO_Viewer.Business.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Port of server.py (load / generate flow) and run_levels.write_sheet.
    /// Register as a singleton: it holds the loaded model and the run state.
    /// </summary>
    public sealed class GaService : IGaService
    {
        private const double PreviewWidth = 1000.0;
        private const int PreviewMaxSegments = 120000;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly object _lock = new();

        private readonly GaStatus _status = new();
        private readonly Dictionary<string, string> _preview = new();
        private readonly Dictionary<string, (string Dwg, string Name)> _dwgCache = new();

        private LoadedModel? _model;
        private string _modelPath = string.Empty;
        private string? _outputDirectory;

        public GaService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public string? OutputDirectory
        {
            get
            {
                lock (_lock)
                    return _outputDirectory;
            }
        }

        // ------------------------------------------------------------------
        // state helpers
        // ------------------------------------------------------------------
        public GaStatus GetStatus()
        {
            lock (_lock)
            {
                return new GaStatus
                {
                    State = _status.State,
                    Progress = _status.Progress,
                    Log = new List<string>(_status.Log),
                    Stats = new GaStats
                    {
                        Lines = _status.Stats.Lines,
                        PipeParts = _status.Stats.PipeParts,
                        SupportParts = _status.Stats.SupportParts
                    },
                    Files = new List<string>(_status.Files),
                    Error = _status.Error,
                    Preview = _status.Preview
                };
            }
        }

        public string? GetPreview(string view)
        {
            lock (_lock)
            {
                return _preview.TryGetValue((view ?? string.Empty).ToUpperInvariant(), out var svg)
                    ? svg
                    : null;
            }
        }

        private void Log(string message)
        {
            lock (_lock)
                _status.Log.Add(message);
        }

        private void SetProgress(int value)
        {
            lock (_lock)
                _status.Progress = value;
        }

        private void SetState(string state)
        {
            lock (_lock)
                _status.State = state;
        }

        private void Fail(Exception ex)
        {
            lock (_lock)
            {
                _status.Error = ex.ToString();
                _status.State = GaStates.Error;
            }
        }

        private bool TryBegin(string state, bool keepStats, out string error)
        {
            lock (_lock)
            {
                if (_status.State == GaStates.Loading || _status.State == GaStates.Generating)
                {
                    error = "Busy";
                    return false;
                }

                _status.State = state;
                _status.Progress = 0;
                _status.Log = new List<string>();
                _status.Files = new List<string>();
                _status.Error = string.Empty;
                _status.Preview = 0;

                if (!keepStats)
                    _status.Stats = new GaStats();

                _preview.Clear();
                error = string.Empty;
                return true;
            }
        }

        // ------------------------------------------------------------------
        // load
        // ------------------------------------------------------------------
        public (bool Ok, string Error) StartLoad(string fbxPath)
        {
            fbxPath = (fbxPath ?? string.Empty).Trim().Trim('"');

            if (!File.Exists(fbxPath))
                return (false, $"File not found: {fbxPath}");

            if (!TryBegin(GaStates.Loading, false, out var error))
                return (false, error);

            Task.Run(() => RunLoad(fbxPath));
            return (true, string.Empty);
        }

        private void RunLoad(string fbxPath)
        {
            try
            {
                Log("Loading FBX model...");

                var model = new FbxModelLoader().Load(
                    fbxPath,
                    (message, fraction) => SetProgress((int)(fraction * 100)));

                lock (_lock)
                {
                    _model = model;
                    _modelPath = fbxPath;

                    _status.Stats = new GaStats
                    {
                        Lines = model.Lines.Count,
                        PipeParts = model.Lines.Sum(l => l.Parts.Count),
                        SupportParts = model.Lines.Sum(l => l.SupportParts.Count)
                    };
                }

                var stats = GetStatus().Stats;

                Log($"Units: 1 file unit = {model.UnitMeters.ToString(CultureInfo.InvariantCulture)} m");
                Log($"Piping lines found: {stats.Lines}");
                Log($"Pipe parts: {stats.PipeParts}");
                Log($"Support parts: {stats.SupportParts}");
                Log($"Load time: {model.LoadSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s");

                SetProgress(100);
                SetState(GaStates.Loaded);
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        }

        // ------------------------------------------------------------------
        // generate
        // ------------------------------------------------------------------
        public (bool Ok, string Error) StartGenerate(IReadOnlyList<double> cutElevationsM, string outputDirectory)
        {
            LoadedModel? model;
            string modelPath;

            lock (_lock)
            {
                model = _model;
                modelPath = _modelPath;
            }

            if (model == null)
                return (false, "Load an FBX model first");

            if (string.IsNullOrWhiteSpace(outputDirectory))
                return (false, "Output folder is empty");

            if (!TryBegin(GaStates.Generating, true, out var error))
                return (false, error);

            lock (_lock)
                _outputDirectory = outputDirectory;

            var cuts = cutElevationsM.ToList();

            Task.Run(async () => await RunGenerateAsync(model, modelPath, outputDirectory, cuts));
            return (true, string.Empty);
        }

        private async Task RunGenerateAsync(
            LoadedModel model,
            string modelPath,
            string outDir,
            List<double> cuts)
        {
            try
            {
                Directory.CreateDirectory(outDir);

                var stem = Path.GetFileNameWithoutExtension(modelPath).Replace(" ", "_");
                var written = new List<string>();

                var runNo = 1;
                var runPattern = new Regex("^" + Regex.Escape(stem) + @"_.*_(\d{3})\.dxf$");
                foreach (var existing in Directory.GetFiles(outDir, "*.dxf"))
                {
                    var found = runPattern.Match(Path.GetFileName(existing));
                    if (found.Success)
                        runNo = Math.Max(runNo, int.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) + 1);
                }

                var tag = runNo.ToString("000", CultureInfo.InvariantCulture);

                Log("Extracting pipe geometry...");
                SetProgress(5);
                var geometry = new GeometryEngine().Extract(model);

                await ResolveDwgAsync(geometry.Keys);

                Log("Creating Plan, Front, Side and Isometric projections...");
                SetProgress(20);
                var projector = new ProjectionEngine();
                var views = projector.GenerateAllViews(geometry);

                Log("Building drawing preview...");
                lock (_lock)
                {
                    _preview[GaLayout.PlanName] = BuildSvg(views[GaView.Plan]);
                    _preview[GaLayout.FrontName] = BuildSvg(views[GaView.Front]);
                    _preview[GaLayout.SideName] = BuildSvg(views[GaView.Side]);
                    _status.Preview = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                }

                // ---- general arrangement sheet ----
                Log("Writing general arrangement sheet...");
                SetProgress(35);

                var ga = new GaLayout();
                var layout = ga.Generate(views);

                var writer = new DxfSheetWriter();
                writer.AddSheetBorder(ga.SheetWidth, ga.SheetHeight, ga.Margin);

                foreach (var viewName in new[] { GaLayout.PlanName, GaLayout.FrontName, GaLayout.SideName })
                {
                    if (layout.TryGetValue(viewName, out var arranged))
                        writer.ExportView(arranged, DwgNumberOf);
                }

                writer.AddScaleNote(ga.ScaleDenominator, ga.Margin);
                writer.AddTitleBlock(
                    ga.SheetWidth,
                    ga.SheetHeight,
                    ga.Margin,
                    BuildTitleFields("GENERAL ARRANGEMENT - PLAN / FRONT / SIDE", ga.ScaleDenominator));

                var gaName = $"{stem}_GA_{tag}.dxf";
                writer.Save(Path.Combine(outDir, gaName));
                written.Add(gaName);
                Log($"Saved: {gaName}  (1:{(int)ga.ScaleDenominator})");

                // ---- level plans ----
                if (cuts.Count > 0)
                {
                    Log("Splitting pipes into elevation levels...");
                    SetProgress(50);

                    var levels = new LevelEngine(cuts).Split(geometry, model.UnitMeters);

                    for (int number = 0; number < levels.Count; number++)
                    {
                        var level = levels[number];
                        var plan = projector.Project(level.Geometry, GaView.Plan);

                        var fileName = $"{stem}_{level.Name.Replace(' ', '_')}_{tag}.dxf";
                        var title = $"PLAN - {level.Name} ({level.Label})";

                        var scale = WriteSheet(plan, title, Path.Combine(outDir, fileName), true);
                        written.Add(fileName);
                        Log($"Saved: {fileName}  (1:{(int)scale})");

                        SetProgress(50 + (int)(35.0 * (number + 1) / Math.Max(levels.Count, 1)));
                    }
                }

                // ---- isometric sheet ----
                Log("Writing isometric sheet...");
                SetProgress(90);

                var isoName = $"{stem}_ISO_{tag}.dxf";
                var isoScale = WriteSheet(views[GaView.Iso], "ISOMETRIC VIEW", Path.Combine(outDir, isoName), true);
                written.Add(isoName);
                Log($"Saved: {isoName}  (1:{(int)isoScale})");

                SetProgress(100);

                lock (_lock)
                    _status.Files = written;

                SetState(GaStates.Done);
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        }

        // ------------------------------------------------------------------
        // one sheet with a single view (port of run_levels.write_sheet)
        // ------------------------------------------------------------------
        private double WriteSheet(
            Dictionary<string, ProjectedLine> viewData,
            string title,
            string filePath,
            bool numbered)
        {
            var ga = new GaLayout();

            if (numbered)
                ga.LegendWidth = 110.0;

            var layout = ga.Generate(viewData, null, null);

            var main = layout[GaLayout.PlanName];
            main.Name = title;

            var writer = new DxfSheetWriter();
            writer.AddSheetBorder(ga.SheetWidth, ga.SheetHeight, ga.Margin);
            writer.ExportView(main, DwgNumberOf);

            var annotations = new AnnotationEngine().CreateAnnotations(main, numbered);
            writer.ExportAnnotations(annotations);

            if (numbered && annotations.Legend.Count > 0)
            {
                var rows = annotations.Legend
                    .Select(l => new LegendRow
                    {
                        Number = l.Number,
                        LineName = l.LineName,
                        DwgNumber = DwgNumberOf(l.LineName),
                        DrawingName = DrawingNameOf(l.LineName)
                    })
                    .ToList();

                var area = main.Area;

                writer.ExportLegend(
                    rows,
                    area.X + area.Width + 10.0,
                    ga.SheetHeight - ga.Margin - 15.0,
                    ga.Margin + 50.0);
            }

            writer.AddScaleNote(ga.ScaleDenominator, ga.Margin);
            writer.AddTitleBlock(
                ga.SheetWidth,
                ga.SheetHeight,
                ga.Margin,
                BuildTitleFields(title, ga.ScaleDenominator));

            writer.Save(filePath);

            return ga.ScaleDenominator;
        }

        private static List<TitleField> BuildTitleFields(string drawing, double scaleDenominator)
        {
            return new List<TitleField>
            {
                new("PROJECT", "PIPING GENERAL ARRANGEMENT"),
                new("DRAWING", drawing),
                new("SCALE", $"1:{(int)scaleDenominator}"),
                new("UNITS", "MILLIMETRES"),
                new("DATE", DateTime.Today.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture))
            };
        }

        // ------------------------------------------------------------------
        // DWG number lookup through the database (ILookupService)
        // ------------------------------------------------------------------
        private async Task ResolveDwgAsync(IEnumerable<string> lineNames)
        {
            var pending = lineNames.Distinct().ToList();

            using var scope = _scopeFactory.CreateScope();
            var lookup = scope.ServiceProvider.GetRequiredService<ILookupService>();

            var failed = false;

            foreach (var name in pending)
            {
                lock (_lock)
                {
                    if (_dwgCache.ContainsKey(name))
                        continue;
                }

                var result = (Dwg: string.Empty, Name: string.Empty);

                if (!failed)
                {
                    try
                    {
                        var group = await lookup.GetGroupByNameAsync(name);
                        var first = group?.Drawings.FirstOrDefault();

                        if (first != null)
                            result = (first.DwgNumber ?? string.Empty, first.Title ?? string.Empty);
                    }
                    catch (Exception ex)
                    {
                        failed = true;
                        Log($"DWG lookup unavailable: {ex.Message}");
                    }
                }

                lock (_lock)
                    _dwgCache[name] = result;
            }
        }

        private string DwgNumberOf(string lineName)
        {
            lock (_lock)
                return _dwgCache.TryGetValue(lineName, out var v) ? v.Dwg : string.Empty;
        }

        private string DrawingNameOf(string lineName)
        {
            lock (_lock)
                return _dwgCache.TryGetValue(lineName, out var v) ? v.Name : string.Empty;
        }

        // ------------------------------------------------------------------
        // SVG preview (port of build_svg)
        // ------------------------------------------------------------------
        private static string BuildSvg(Dictionary<string, ProjectedLine> viewData)
        {
            var segments = new List<(double X1, double Y1, double X2, double Y2)>();

            foreach (var line in viewData.Values)
            {
                foreach (var edge in line.Edges)
                    segments.Add((edge.Start.X, edge.Start.Y, edge.End.X, edge.End.Y));
            }

            if (segments.Count == 0)
            {
                return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\"></svg>";
            }

            var minX = segments.Min(s => Math.Min(s.X1, s.X2));
            var maxX = segments.Max(s => Math.Max(s.X1, s.X2));
            var minY = segments.Min(s => Math.Min(s.Y1, s.Y2));
            var maxY = segments.Max(s => Math.Max(s.Y1, s.Y2));

            var width = Math.Max(maxX - minX, 1e-9);
            var height = Math.Max(maxY - minY, 1e-9);
            var scale = PreviewWidth / Math.Max(width, height);

            var viewW = width * scale;
            var viewH = height * scale;

            var seen = new HashSet<(double, double, double, double)>();
            var parts = new List<string>();

            foreach (var (x1, y1, x2, y2) in segments)
            {
                var ax = Math.Round((x1 - minX) * scale, 1);
                var ay = Math.Round((maxY - y1) * scale, 1);
                var bx = Math.Round((x2 - minX) * scale, 1);
                var by = Math.Round((maxY - y2) * scale, 1);

                if (ax == bx && ay == by)
                    continue;

                var swap = ax > bx || (ax == bx && ay > by);
                var key = swap ? (bx, by, ax, ay) : (ax, ay, bx, by);

                if (!seen.Add(key))
                    continue;

                parts.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"M{ax:0.0} {ay:0.0}L{bx:0.0} {by:0.0}"));
            }

            if (parts.Count > PreviewMaxSegments)
            {
                var step = parts.Count / (double)PreviewMaxSegments;
                var sampled = new List<string>(PreviewMaxSegments);

                for (int i = 0; i < PreviewMaxSegments; i++)
                    sampled.Add(parts[(int)(i * step)]);

                parts = sampled;
            }

            var sb = new StringBuilder();
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"-5 -5 ");
            sb.Append((viewW + 10).ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(' ');
            sb.Append((viewH + 10).ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append("\" preserveAspectRatio=\"xMidYMid meet\">");
            sb.Append("<path d=\"");
            foreach (var part in parts)
                sb.Append(part);
            sb.Append("\" fill=\"none\" stroke=\"#2b4a5e\" stroke-width=\"1\" ");
            sb.Append("vector-effect=\"non-scaling-stroke\" stroke-linecap=\"round\"/></svg>");

            return sb.ToString();
        }
    }
}