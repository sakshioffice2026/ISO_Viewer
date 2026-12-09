using ISO_Viewer.Business.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ISO_Viewer.Controllers
{
    [ApiController]
    [Route("api/lookup")]
    public class LookupController : ControllerBase
    {
        private readonly ILookupService _lookupService;

        public LookupController(ILookupService lookupService)
        {
            _lookupService = lookupService;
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
    }
}