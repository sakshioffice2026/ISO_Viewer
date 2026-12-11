using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Repository.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ISO_Viewer.Controllers
{
    public class AdminController : Controller
    {
        private const long MaxUploadBytes = 524288000; // 500 MB

        private readonly ILookupService _lookupService;
        private readonly IDrawingService _drawingService;
        private readonly IExcelReader _excelReader;
        private readonly IModelReader _modelReader;
        private readonly IGroupOverrideRepository _overrideRepository;
        private readonly IWebHostEnvironment _environment;

        public AdminController(
            ILookupService lookupService,
            IDrawingService drawingService,
            IExcelReader excelReader,
            IModelReader modelReader,
            IGroupOverrideRepository overrideRepository,
            IWebHostEnvironment environment)
        {
            _lookupService = lookupService;
            _drawingService = drawingService;
            _excelReader = excelReader;
            _modelReader = modelReader;
            _overrideRepository = overrideRepository;
            _environment = environment;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UploadExcel(IFormFile? file)
        {
            if (file == null || file.Length == 0 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Select an .xlsx file.";
                return RedirectToAction(nameof(Index));
            }

            var tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
            try
            {
                using (var stream = System.IO.File.Create(tempPath))
                {
                    await file.CopyToAsync(stream);
                }

                var count = await _excelReader.ImportAsync(tempPath);
                TempData["Message"] = count == 0
                    ? "No valid rows found. Nothing was changed."
                    : $"Imported {count} pipe line spec rows.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Excel import failed: " + ex.Message;
            }
            finally
            {
                if (System.IO.File.Exists(tempPath))
                    System.IO.File.Delete(tempPath);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [RequestSizeLimit(MaxUploadBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
        public async Task<IActionResult> UploadDxf(List<IFormFile>? files)
        {
            if (files == null || files.Count == 0)
            {
                TempData["Error"] = "Select one or more .dxf files.";
                return RedirectToAction(nameof(Index));
            }

            var folder = Path.Combine(_environment.WebRootPath, "dxf");
            Directory.CreateDirectory(folder);

            var done = 0;
            var failed = new List<string>();
            string? firstError = null;

            foreach (var file in files)
            {
                var fileName = Path.GetFileName(file.FileName);
                if (file.Length == 0 || !fileName.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase))
                {
                    failed.Add(fileName);
                    continue;
                }

                try
                {
                    var physicalPath = Path.Combine(folder, fileName);
                    using (var stream = System.IO.File.Create(physicalPath))
                    {
                        await file.CopyToAsync(stream);
                    }

                    await _drawingService.RegisterDxfAsync("dxf/" + fileName, physicalPath);
                    done++;
                }
                catch (Exception ex)
                {
                    firstError ??= ex.GetType().Name + ": " + (ex.InnerException?.Message ?? ex.Message);
                    failed.Add(fileName);
                }
            }

            TempData["Message"] = $"Registered {done} DXF file(s).";
            if (failed.Count > 0)
                TempData["Error"] = $"Failed {failed.Count} file(s). Reason: {firstError}. First files: " + string.Join(", ", failed.Take(3));

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [RequestSizeLimit(MaxUploadBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
        public async Task<IActionResult> UploadModel(List<IFormFile>? files)
        {
            var valid = (files ?? new List<IFormFile>())
                .Where(f => f.Length > 0 &&
                    (f.FileName.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ||
                     f.FileName.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (valid.Count == 0)
            {
                TempData["Error"] = "Select one or more .glb or .fbx files.";
                return RedirectToAction(nameof(Index));
            }

            var folder = Path.Combine(_environment.WebRootPath, "models");
            Directory.CreateDirectory(folder);

            var saved = 0;
            var added = 0;
            var failed = new List<string>();

            foreach (var file in valid)
            {
                try
                {
                    var physicalPath = Path.Combine(folder, Path.GetFileName(file.FileName));

                    using (var stream = System.IO.File.Create(physicalPath))
                    {
                        await file.CopyToAsync(stream);
                    }

                    var names = _modelReader.GetGroupNames(physicalPath);
                    added += await _lookupService.SyncGroupsAsync(names);
                    saved++;
                }
                catch (Exception ex)
                {
                    failed.Add(file.FileName + " (" + ex.Message + ")");
                }
            }

            if (saved > 0)
                TempData["Message"] = $"{saved} model(s) saved. {added} new line groups.";
            if (failed.Count > 0)
                TempData["Error"] = "Failed: " + string.Join(", ", failed);

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> RunMatching()
        {
            var count = await _lookupService.RunMatchingAsync();
            TempData["Message"] = $"Matching finished. {count} links created.";
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Overrides()
        {
            ViewBag.Groups = await _lookupService.GetAllGroupsAsync();
            ViewBag.Drawings = await _drawingService.GetAllAsync();
            var overrides = await _overrideRepository.GetAllAsync();
            return View(overrides);
        }

        [HttpPost]
        public async Task<IActionResult> AddOverride(string groupName, string dwgNumber)
        {
            if (string.IsNullOrWhiteSpace(groupName) || string.IsNullOrWhiteSpace(dwgNumber))
            {
                TempData["Error"] = "Select a group and a drawing.";
                return RedirectToAction(nameof(Overrides));
            }

            try
            {
                await _overrideRepository.AddAsync(new GroupOverride
                {
                    GroupName = groupName,
                    DwgNumber = dwgNumber,
                    CreatedAt = DateTime.Now
                });
                await _lookupService.RunMatchingAsync();
                TempData["Message"] = "Override added and matching re-run.";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] = "This override already exists.";
            }

            return RedirectToAction(nameof(Overrides));
        }

        [HttpPost]
        public async Task<IActionResult> DeleteOverride(int id)
        {
            await _overrideRepository.DeleteAsync(id);
            await _lookupService.RunMatchingAsync();
            TempData["Message"] = "Override removed and matching re-run.";
            return RedirectToAction(nameof(Overrides));
        }
    }
}