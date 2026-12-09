using System.Text.RegularExpressions;
using ClosedXML.Excel;
using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;

namespace ISO_Viewer.Business.Services
{
    public class ExcelImportService : IExcelReader
    {
        private const string SheetName = "PIPE LINE SUMMARY";
        private static readonly Regex DwgPattern = new(@"^50_091_\d+$", RegexOptions.Compiled);

        private readonly IPipeLineSpecRepository _specRepository;

        public ExcelImportService(IPipeLineSpecRepository specRepository)
        {
            _specRepository = specRepository;
        }

        public async Task<int> ImportAsync(string physicalPath)
        {
            var specs = new List<PipeLineSpec>();

            using (var workbook = new XLWorkbook(physicalPath))
            {
                var sheet = workbook.Worksheet(SheetName);

                foreach (var row in sheet.RowsUsed())
                {
                    var dwgNumber = row.Cell(9).GetString().Trim();
                    if (!DwgPattern.IsMatch(dwgNumber))
                        continue;

                    specs.Add(new PipeLineSpec
                    {
                        Media = Clean(row.Cell(1).GetString()),
                        Unit = StripParentheses(row.Cell(2).GetString()),
                        Flange = Clean(row.Cell(3).GetString()),
                        EndFlange = Clean(row.Cell(5).GetString()),
                        EndLine = StripParentheses(row.Cell(6).GetString()),
                        Nd = Clean(row.Cell(7).GetString()),
                        DwgNumber = dwgNumber,
                        CreatedAt = DateTime.Now
                    });
                }
            }

            if (specs.Count == 0)
                return 0;

            await _specRepository.DeleteAllAsync();
            await _specRepository.AddRangeAsync(specs);
            return specs.Count;
        }

        private static string? Clean(string value)
        {
            value = value.Trim();
            return value.Length == 0 ? null : value;
        }

        private static string? StripParentheses(string value)
        {
            return Clean(value.Replace("(", "").Replace(")", ""));
        }
    }
}