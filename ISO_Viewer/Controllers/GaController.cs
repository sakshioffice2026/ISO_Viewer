using System.Text.RegularExpressions;
using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Business.GA;
using Microsoft.AspNetCore.Mvc;

namespace ISO_Viewer.Controllers
{
    public class GaController : Controller
    {
        private const long MaxUploadBytes = 2097152000; // 2000 MB

        private readonly IGaService _gaService;
        private readonly IWebHostEnvironment _environment;

        public GaController(IGaService gaService, IWebHostEnvironment environment)
        {
            _gaService = gaService;
            _environment = environment;
        }

        private string UploadFolder => Path.Combine(_environment.ContentRootPath, "App_Data", "ga-uploads");

        private string OutputFolder => Path.Combine(_environment.WebRootPath, "ga-output");

        private static string SafeName(string? name)
        {
            var clean = Path.GetFileName((name ?? string.Empty).Replace('\\', '/'));
            clean = Regex.Replace(clean, @"[^A-Za-z0-9._ -]", "_").Trim(' ', '.');
            return string.IsNullOrEmpty(clean) ? "model.fbx" : clean;
        }

        private bool IsBusy()
        {
            var state = _gaService.GetStatus().State;
            return state == GaStates.Loading || state == GaStates.Generating;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        [RequestSizeLimit(MaxUploadBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
        public async Task<IActionResult> Upload(IFormFile? file)
        {
            if (IsBusy())
                return StatusCode(409, new { error = "Busy" });

            if (file == null || file.Length == 0)
                return BadRequest(new { error = "Empty file" });

            var name = SafeName(file.FileName);
            if (!name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "Only .fbx files are accepted" });

            Directory.CreateDirectory(UploadFolder);

            var finalPath = Path.Combine(UploadFolder, name);
            var tempPath = finalPath + ".part";

            await using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
            {
                await file.CopyToAsync(stream);
            }

            System.IO.File.Move(tempPath, finalPath, true);

            return Json(new { ok = true, fileName = name });
        }

        public class LoadRequest
        {
            public string? FileName { get; set; }
        }

        public class GenerateRequest
        {
            public List<double>? Cuts { get; set; }
        }

        [HttpPost]
        public IActionResult Load([FromBody] LoadRequest request)
        {
            var name = SafeName(request?.FileName);
            var path = Path.Combine(UploadFolder, name);

            var (ok, error) = _gaService.StartLoad(path);

            if (!ok)
                return error == "Busy"
                    ? StatusCode(409, new { error })
                    : BadRequest(new { error });

            return Json(new { ok = true });
        }

        [HttpPost]
        public IActionResult Generate([FromBody] GenerateRequest? request)
        {
            var cuts = (request?.Cuts ?? new List<double>()).ToList();

            Directory.CreateDirectory(OutputFolder);

            var (ok, error) = _gaService.StartGenerate(cuts, OutputFolder);

            if (!ok)
                return error == "Busy"
                    ? StatusCode(409, new { error })
                    : BadRequest(new { error });

            return Json(new { ok = true });
        }

        [HttpGet]
        public IActionResult Status()
        {
            return Json(_gaService.GetStatus());
        }

        [HttpGet]
        public IActionResult Preview(string view)
        {
            var svg = _gaService.GetPreview(view);

            if (svg == null)
                return NotFound("No preview");

            return Content(svg, "image/svg+xml");
        }

        [HttpGet]
        public IActionResult Download(string file)
        {
            var name = Path.GetFileName(file ?? string.Empty);

            if (string.IsNullOrEmpty(name) || !name.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase))
                return NotFound();

            var folder = _gaService.OutputDirectory ?? OutputFolder;
            var path = Path.Combine(folder, name);

            if (!System.IO.File.Exists(path))
                return NotFound();

            return PhysicalFile(path, "application/dxf", name);
        }
    }
}