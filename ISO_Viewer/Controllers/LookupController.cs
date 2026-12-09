using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Business.Services;
using Microsoft.AspNetCore.Mvc;

namespace ISO_Viewer.Controllers
{
    [ApiController]
    [Route("api/lookup")]
    public class LookupController : ControllerBase
    {
        private readonly ILookupService _lookupService;
        private readonly IDrawingService _drawingService;

        public LookupController(ILookupService lookupService, IDrawingService drawingService)
        {
            _lookupService = lookupService;
            _drawingService = drawingService;
        }

        // GET api/lookup/groups
        [HttpGet("groups")]
        public async Task<IActionResult> GetGroups()
        {
            var groups = await _lookupService.GetAllGroupsAsync();
            return Ok(groups);
        }

        // GET api/lookup/group?name=CIP-55-R
        [HttpGet("group")]
        public async Task<IActionResult> GetGroup([FromQuery] string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return BadRequest();

            var group = await _lookupService.GetGroupByNameAsync(name);
            if (group == null)
                return NotFound();

            return Ok(group);
        }

        // GET api/lookup/drawings
        [HttpGet("drawings")]
        public async Task<IActionResult> GetDrawings()
        {
            var drawings = await _drawingService.GetAllAsync();
            return Ok(drawings);
        }
    }
}