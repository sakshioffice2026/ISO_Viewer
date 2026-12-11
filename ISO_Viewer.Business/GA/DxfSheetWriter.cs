using netDxf;
using netDxf.Blocks;
using netDxf.Entities;
using netDxf.Header;
using netDxf.Tables;
using netDxf.Units;
using System.Text;
using System.Text.RegularExpressions;
using DxfText = netDxf.Entities.Text;

namespace ISO_Viewer.Business.GA
{
    /// <summary>
    /// Port of dxf_exporter.py. Writes one GA sheet to a DXF file with netDXF.
    /// </summary>
    public sealed class DxfSheetWriter
    {
        private static readonly Regex LayerInvalid = new(@"[<>/\\"":;?*|=`,]", RegexOptions.Compiled);
        private static readonly Regex BlockInvalid = new(@"[<>/\\"":;?*|=`,\s]", RegexOptions.Compiled);

        private static readonly short[] LineColors =
        {
            1, 2, 3, 4, 5, 6, 30, 40, 50, 70, 90, 110, 130,
            150, 170, 190, 210, 230, 250, 10, 20, 60, 100, 140
        };

        private static readonly uint[] CrcTable = BuildCrcTable();

        private DxfDocument _doc = null!;
        private readonly Dictionary<string, Layer> _layers = new();
        private readonly HashSet<string> _blockNames = new();

        public DxfSheetWriter()
        {
            CreateDocument();
        }

        // ------------------------------------------------------------------
        // document / layers
        // ------------------------------------------------------------------
        public void CreateDocument()
        {
            _doc = new DxfDocument();
            _doc.DrawingVariables.AcadVer = DxfVersion.AutoCad2013;
            _doc.DrawingVariables.InsUnits = DrawingUnits.Millimeters;

            _layers.Clear();
            _blockNames.Clear();

            GetLayer("GA-TEXT", 7);
            GetLayer("GA-LEADERS", 7);
        }

        private Layer GetLayer(string name, short color)
        {
            if (_layers.TryGetValue(name, out var existing))
                return existing;

            var layer = new Layer(name)
            {
                Color = new AciColor(color)
            };

            _layers[name] = layer;
            return layer;
        }

        private Layer GetLineLayer(string lineNumber, short color)
        {
            var name = LayerInvalid.Replace(lineNumber ?? string.Empty, "_");
            if (string.IsNullOrWhiteSpace(name))
                name = "UNKNOWN";

            return GetLayer(name, color);
        }

        private string BlockName(string lineNumber)
        {
            var baseName = "PIPE_" + BlockInvalid.Replace(lineNumber ?? string.Empty, "_");
            if (baseName.Length > 200)
                baseName = baseName.Substring(0, 200);

            var name = baseName;
            var counter = 2;

            while (_blockNames.Contains(name))
            {
                name = $"{baseName}_{counter}";
                counter++;
            }

            _blockNames.Add(name);
            return name;
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }

        private static uint Crc32(string text)
        {
            uint crc = 0xFFFFFFFFu;
            foreach (var b in Encoding.UTF8.GetBytes(text))
                crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        // ------------------------------------------------------------------
        // views
        // ------------------------------------------------------------------
        /// <summary>
        /// Draw the projected pipe edges, one DXF block per piping line.
        /// dwgLookup returns the drawing number for a line name (may be null).
        /// </summary>
        public void ExportView(ArrangedView view, Func<string, string>? dwgLookup = null)
        {
            var byLine = new Dictionary<string, List<ArrangedEdge>>();

            foreach (var edge in view.Edges)
            {
                var key = string.IsNullOrEmpty(edge.LineNumber) ? "UNKNOWN" : edge.LineNumber;

                if (!byLine.TryGetValue(key, out var list))
                {
                    list = new List<ArrangedEdge>();
                    byLine[key] = list;
                }

                list.Add(edge);
            }

            foreach (var (lineNumber, edges) in byLine)
            {
                var colorIndex = (int)(Crc32(lineNumber) % (uint)LineColors.Length);
                var layer = GetLineLayer(lineNumber, LineColors[colorIndex]);

                var block = new Block(BlockName(lineNumber));

                foreach (var edge in edges)
                {
                    block.Entities.Add(new Line(
                        new Vector2(edge.Start.X, edge.Start.Y),
                        new Vector2(edge.End.X, edge.End.Y))
                    {
                        Layer = layer
                    });
                }

                var dwgNumber = string.Empty;
                if (dwgLookup != null)
                {
                    try
                    {
                        dwgNumber = dwgLookup(lineNumber) ?? string.Empty;
                    }
                    catch
                    {
                        dwgNumber = string.Empty;
                    }
                }

                block.AttributeDefinitions.Add(new AttributeDefinition("LINE_NAME")
                {
                    Layer = layer,
                    Height = 2.5,
                    Position = new Vector3(0, 0, 0),
                    Value = lineNumber,
                    Flags = AttributeFlags.Hidden
                });

                block.AttributeDefinitions.Add(new AttributeDefinition("DWG_NUMBER")
                {
                    Layer = layer,
                    Height = 2.5,
                    Position = new Vector3(0, -4, 0),
                    Value = dwgNumber,
                    Flags = AttributeFlags.Hidden
                });

                var insert = new Insert(block, new Vector2(0, 0))
                {
                    Layer = layer
                };

                foreach (var attribute in insert.Attributes)
                {
                    if (attribute.Tag == "LINE_NAME")
                        attribute.Value = lineNumber;
                    else if (attribute.Tag == "DWG_NUMBER")
                        attribute.Value = dwgNumber;
                }

                _doc.Entities.Add(insert);
            }

            AddViewTitle(view.Name, view.Area);
        }

        public void AddViewTitle(string viewName, ViewArea? area)
        {
            if (area == null)
                return;

            AddText(
                string.IsNullOrEmpty(viewName) ? "VIEW" : viewName,
                area.X,
                area.Y + area.Height + 5.0,
                5.0,
                "GA-TEXT");
        }

        // ------------------------------------------------------------------
        // annotations (leader + number, drawn with lines, text and arrow)
        // ------------------------------------------------------------------
        public void ExportAnnotations(AnnotationResult result)
        {
            var textHeight = result.TextHeight > 0 ? result.TextHeight : 3.0;
            var arrow = textHeight * 2.0 / 3.0;
            var layer = GetLayer("GA-LEADERS", 7);

            foreach (var annotation in result.Annotations)
            {
                var anchor = annotation.LeaderStart;
                var end = annotation.LeaderEnd;

                // leader line
                _doc.Entities.Add(new Line(
                    new Vector2(anchor.X, anchor.Y),
                    new Vector2(end.X, end.Y))
                {
                    Layer = layer
                });

                // arrow head at the pipe end
                var dx = end.X - anchor.X;
                var dy = end.Y - anchor.Y;
                var length = Math.Sqrt(dx * dx + dy * dy);

                if (length > 1e-9)
                {
                    var ux = dx / length;
                    var uy = dy / length;
                    var px = -uy;
                    var py = ux;

                    var baseX = anchor.X + ux * arrow * 1.5;
                    var baseY = anchor.Y + uy * arrow * 1.5;
                    var half = arrow * 0.5;

                    _doc.Entities.Add(new Solid(
                        new Vector2(anchor.X, anchor.Y),
                        new Vector2(baseX + px * half, baseY + py * half),
                        new Vector2(baseX - px * half, baseY - py * half))
                    {
                        Layer = layer
                    });
                }

                // label text
                var text = new DxfText(
                    annotation.Label,
                    new Vector2(annotation.LabelPosition.X, annotation.LabelPosition.Y),
                    textHeight)
                {
                    Layer = layer,
                    WidthFactor = 0.85
                };
                _doc.Entities.Add(text);

                // text frame
                var width = annotation.Label.Length * textHeight * 0.65;
                var pad = 0.5;
                var x0 = annotation.LabelPosition.X - pad;
                var y0 = annotation.LabelPosition.Y - pad;
                var x1 = annotation.LabelPosition.X + width + pad;
                var y1 = annotation.LabelPosition.Y + textHeight + pad;

                _doc.Entities.Add(new Polyline2D(
                    new[]
                    {
                        new Vector2(x0, y0),
                        new Vector2(x1, y0),
                        new Vector2(x1, y1),
                        new Vector2(x0, y1)
                    },
                    true)
                {
                    Layer = layer
                });
            }
        }

        // ------------------------------------------------------------------
        // sheet furniture
        // ------------------------------------------------------------------
        public void AddSheetBorder(double sheetWidth, double sheetHeight, double margin)
        {
            var layer = GetLayer("GA-BORDER", 7);

            _doc.Entities.Add(new Polyline2D(
                new[]
                {
                    new Vector2(0, 0),
                    new Vector2(sheetWidth, 0),
                    new Vector2(sheetWidth, sheetHeight),
                    new Vector2(0, sheetHeight)
                },
                true)
            {
                Layer = layer
            });

            _doc.Entities.Add(new Polyline2D(
                new[]
                {
                    new Vector2(margin, margin),
                    new Vector2(sheetWidth - margin, margin),
                    new Vector2(sheetWidth - margin, sheetHeight - margin),
                    new Vector2(margin, sheetHeight - margin)
                },
                true)
            {
                Layer = layer
            });
        }

        public void AddScaleNote(double scaleDenominator, double margin)
        {
            AddText(
                $"SCALE 1:{(int)scaleDenominator}",
                margin,
                margin / 2.0 - 2.5,
                5.0,
                "GA-TEXT");
        }

        public void AddTitleBlock(double sheetWidth, double sheetHeight, double margin, List<TitleField> fields)
        {
            var layer = GetLayer("GA-BORDER", 7);

            const double blockWidth = 180.0;
            const double rowHeight = 9.0;
            const double labelWidth = 45.0;

            var right = sheetWidth - margin;
            var bottom = margin;
            var left = right - blockWidth;
            var top = bottom + rowHeight * fields.Count;

            _doc.Entities.Add(new Polyline2D(
                new[]
                {
                    new Vector2(left, bottom),
                    new Vector2(right, bottom),
                    new Vector2(right, top),
                    new Vector2(left, top)
                },
                true)
            {
                Layer = layer
            });

            AddLine(left + labelWidth, bottom, left + labelWidth, top, layer);

            for (int index = 0; index < fields.Count; index++)
            {
                var rowTop = top - index * rowHeight;
                var rowBottom = rowTop - rowHeight;

                if (index > 0)
                    AddLine(left, rowTop, right, rowTop, layer);

                var textY = rowBottom + 2.8;

                AddText(fields[index].Label, left + 2.0, textY, 2.5, "GA-TEXT");
                AddText(fields[index].Value, left + labelWidth + 2.0, textY, 3.5, "GA-TEXT");
            }
        }

        // ------------------------------------------------------------------
        // legend / line list
        // ------------------------------------------------------------------
        public void ExportLegend(
            List<LegendRow> legend,
            double xLeft,
            double yTop,
            double yBottom,
            double columnWidth = 110.0,
            string title = "LINE LIST")
        {
            var layer = GetLayer("GA-TEXT", 7);

            const double wNo = 6.0;
            const double wLine = 40.0;
            const double wDname = 38.0;
            const double wDwg = 17.0;
            var wCount = columnWidth - (wNo + wLine + wDname + wDwg);
            const double rowH = 3.5;
            const double textH = 1.6;
            const double nameH = 1.3;

            const double xLine = wNo;
            const double xDname = xLine + wLine;
            const double xDwg = xDname + wDname;
            const double xCount = xDwg + wDwg;

            var nameCounts = new Dictionary<string, int>();
            foreach (var row in legend)
            {
                if (!string.IsNullOrEmpty(row.DrawingName))
                {
                    nameCounts.TryGetValue(row.DrawingName, out var c);
                    nameCounts[row.DrawingName] = c + 1;
                }
            }

            void LegendText(string value, double x, double y, double height, double cellWidth)
            {
                value ??= string.Empty;
                double factor = 0.85;

                if (value.Length > 0)
                {
                    var avail = cellWidth - 1.5;
                    var need = value.Length * height * 1.1;

                    if (need * factor > avail)
                    {
                        factor = avail / need;
                        if (factor < 0.4)
                        {
                            factor = 0.4;
                            height = avail / (value.Length * 1.1 * factor);
                        }
                    }
                }

                _doc.Entities.Add(new DxfText(value, new Vector2(x, y), height)
                {
                    Layer = layer,
                    WidthFactor = factor
                });
            }

            AddText(title, xLeft, yTop, 4.0, "GA-TEXT");

            var tableTop = yTop - 6.0;
            var available = tableTop - yBottom;
            var rowsPerColumn = Math.Max(1, (int)Math.Floor(available / rowH) - 1);

            var x = xLeft;

            for (int start = 0; start < legend.Count; start += rowsPerColumn)
            {
                var chunk = legend.Skip(start).Take(rowsPerColumn).ToList();

                var y = tableTop;
                AddLine(x, y, x + columnWidth, y, layer);

                // header
                var ty = y - rowH + 1.0;
                LegendText("NO", x + 1.0, ty, textH, wNo);
                LegendText("LINE NUMBER", x + xLine + 1.0, ty, textH, wLine);
                LegendText("DWG NAME", x + xDname + 1.0, ty, textH, wDname);
                LegendText("DWG NUMBER", x + xDwg + 1.0, ty, textH, wDwg);
                LegendText("COUNT", x + xCount + 1.0, ty, textH, wCount);
                y -= rowH;
                AddLine(x, y, x + columnWidth, y, layer);

                // data rows
                foreach (var row in chunk)
                {
                    var count = !string.IsNullOrEmpty(row.DrawingName)
                        ? nameCounts[row.DrawingName]
                        : 1;

                    var yNext = y - rowH;
                    ty = yNext + 1.0;

                    LegendText(row.Number, x + 1.0, ty, textH, wNo);
                    LegendText(row.LineName, x + xLine + 1.0, ty, textH, wLine);

                    if (!string.IsNullOrEmpty(row.DrawingName))
                        LegendText(row.DrawingName, x + xDname + 1.0, ty + 0.15, nameH, wDname);

                    LegendText(row.DwgNumber, x + xDwg + 1.0, ty, textH, wDwg);
                    LegendText(count.ToString(), x + xCount + 1.0, ty, textH, wCount);

                    AddLine(x, yNext, x + columnWidth, yNext, layer);
                    y = yNext;
                }

                // vertical lines
                foreach (var xx in new[]
                {
                    x,
                    x + xLine,
                    x + xDname,
                    x + xDwg,
                    x + xCount,
                    x + columnWidth
                })
                {
                    AddLine(xx, tableTop, xx, y, layer);
                }

                x += columnWidth + 5.0;
            }
        }

        // ------------------------------------------------------------------
        // save
        // ------------------------------------------------------------------
        public string Save(string filePath)
        {
            _doc.Save(filePath);
            return filePath;
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------
        private void AddLine(double x1, double y1, double x2, double y2, Layer layer)
        {
            _doc.Entities.Add(new Line(new Vector2(x1, y1), new Vector2(x2, y2))
            {
                Layer = layer
            });
        }

        private void AddText(string value, double x, double y, double height, string layerName)
        {
            _doc.Entities.Add(new DxfText(value ?? string.Empty, new Vector2(x, y), height)
            {
                Layer = GetLayer(layerName, 7)
            });
        }
    }
}