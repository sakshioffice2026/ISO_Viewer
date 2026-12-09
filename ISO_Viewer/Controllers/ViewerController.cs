using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Model.ViewModel;
using Microsoft.AspNetCore.Mvc;

namespace ISO_Viewer.Controllers
{
    public class ViewerController : Controller
    {
        private readonly ILookupService _lookupService;
        private readonly IDrawingService _drawingService;
        private readonly IWebHostEnvironment _environment;

        public ViewerController(ILookupService lookupService, IDrawingService drawingService, IWebHostEnvironment environment)
        {
            _lookupService = lookupService;
            _drawingService = drawingService;
            _environment = environment;
        }

        public async Task<IActionResult> Index()
        {
            var groups = await _lookupService.GetAllGroupsAsync();
            var drawings = await _drawingService.GetAllAsync();

            var modelsFolder = Path.Combine(_environment.WebRootPath, "models");
            var modelUrls = Directory.Exists(modelsFolder)
                ? Directory.GetFiles(modelsFolder)
                    .Where(f => f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => "/models/" + Uri.EscapeDataString(Path.GetFileName(f)))
                    .ToList()
                : new List<string>();

            var model = new ViewerViewModel
            {
                ModelUrls = modelUrls,
                TotalGroups = groups.Count,
                TotalDrawings = drawings.Count
            };

            return View(model);
        }
    }
}
    