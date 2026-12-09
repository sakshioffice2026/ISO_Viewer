using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Model.DTOs;
using ISO_Viewer.Repository.Contracts;
using netDxf;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ISO_Viewer.Business.Services
{
    public class DrawingService : IDrawingService
    {
        private static readonly Regex DwgPattern = new(@"^50_091_\d+$", RegexOptions.Compiled);
        private static readonly Regex DwgInFileName = new(@"50_091_\d+", RegexOptions.Compiled);

        private readonly IDrawingRepository _drawingRepository;

        public DrawingService(IDrawingRepository drawingRepository)
        {
            _drawingRepository = drawingRepository;
        }

        public async Task<List<DrawingDto>> GetAllAsync()
        {
            var drawings = await _drawingRepository.GetAllAsync();
            return drawings.Select(ToDto).ToList();
        }

        public async Task<DrawingDto?> GetByDwgNumberAsync(string dwgNumber)
        {
            var drawing = await _drawingRepository.GetByDwgNumberAsync(dwgNumber);
            return drawing == null ? null : ToDto(drawing);
        }

        public async Task<DrawingDto?> RegisterDxfAsync(string relativePath, string physicalPath)
        {
            string? dwgNo = null;
            string? lineNumber = null;

            var doc = DxfDocument.Load(physicalPath);
            if (doc != null)
            {
                foreach (var insert in doc.Entities.Inserts)
                {
                    if (!string.Equals(insert.Block.Name, "TEMPLATE", StringComparison.OrdinalIgnoreCase))
                        continue;

                    foreach (var attr in insert.Attributes)
                    {
                        if (string.Equals(attr.Tag, "DWG-NO", StringComparison.OrdinalIgnoreCase))
                            dwgNo = attr.Value?.Trim();
                        else if (string.Equals(attr.Tag, "LINE-NUMBER", StringComparison.OrdinalIgnoreCase))
                            lineNumber = attr.Value?.Trim();
                    }
                    break;
                }
            }

            if (string.IsNullOrEmpty(dwgNo) || !DwgPattern.IsMatch(dwgNo))
            {
                var fileName = Path.GetFileNameWithoutExtension(physicalPath);
                var match = DwgInFileName.Match(fileName);
                dwgNo = match.Success ? match.Value : fileName;
            }

            var existing = await _drawingRepository.GetByDwgNumberAsync(dwgNo);
            if (existing == null)
            {
                existing = new Drawing
                {
                    DwgNumber = dwgNo,
                    Title = lineNumber,
                    DxfPath = relativePath,
                    IsActive = true,
                    CreatedAt = DateTime.Now
                };
                await _drawingRepository.AddAsync(existing);
            }
            else
            {
                existing.DxfPath = relativePath;
                if (!string.IsNullOrEmpty(lineNumber))
                    existing.Title = lineNumber;
                await _drawingRepository.UpdateAsync(existing);
            }

            return ToDto(existing);
        }

        private static DrawingDto ToDto(Drawing d)
        {
            return new DrawingDto
            {
                DwgNumber = d.DwgNumber,
                Title = d.Title,
                DxfPath = d.DxfPath
            };
        }
    }
}