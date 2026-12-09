using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Model.ViewModel;
using Microsoft.AspNetCore.Mvc;

namespace ISO_Viewer.Controllers
{
    public class ViewerController : Controller
    {
        private readonly ILookupService _lookupService;
        private readonly IDrawingService _drawingService;

        public ViewerController(ILookupService lookupService, IDrawingService drawingService)
        {
            _lookupService = lookupService;
            _drawingService = drawingService;
        }

        public async Task<IActionResult> Index()
        {
            var groups = await _lookupService.GetAllGroupsAsync();
            var drawings = await _drawingService.GetAllAsync();

            var model = new ViewerViewModel
            {
                TotalGroups = groups.Count,
                TotalDrawings = drawings.Count
            };

            return View(model);
        }
    }
}