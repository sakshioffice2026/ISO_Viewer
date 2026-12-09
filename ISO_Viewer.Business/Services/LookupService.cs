using ISO_Viewer.Business.Contracts;
using ISO_Viewer.Database.Entities;
using ISO_Viewer.Model.DTOs;
using ISO_Viewer.Repository.Contracts;
using ISO_Viewer.Utilities;


namespace ISO_Viewer.Business.Services
{
    public class LookupService : ILookupService
    {
        private readonly ILineGroupRepository _groupRepo;
        private readonly IDrawingRepository _drawingRepo;
        private readonly IPipeLineSpecRepository _specRepo;
        private readonly IGroupOverrideRepository _overrideRepo;
        private readonly ILineGroupDrawingRepository _linkRepo;

        public LookupService(
            ILineGroupRepository groupRepo,
            IDrawingRepository drawingRepo,
            IPipeLineSpecRepository specRepo,
            IGroupOverrideRepository overrideRepo,
            ILineGroupDrawingRepository linkRepo)
        {
            _groupRepo = groupRepo;
            _drawingRepo = drawingRepo;
            _specRepo = specRepo;
            _overrideRepo = overrideRepo;
            _linkRepo = linkRepo;
        }

        public async Task<List<LineGroupDto>> GetAllGroupsAsync()
        {
            var groups = await _groupRepo.GetAllAsync();

            return groups.Select(g => new LineGroupDto
            {
                Id = g.Id,
                GroupName = g.GroupName,
                DrawingCount = g.LineGroupDrawings.Count
            }).ToList();
        }

        public async Task<LineGroupDto?> GetGroupByNameAsync(string groupName)
        {
            var group = await _groupRepo.GetByNameAsync(groupName);
            if (group == null) return null;

            var dwgNumbers = group.LineGroupDrawings.Select(l => l.DwgNumber).ToList();
            var drawings = await _drawingRepo.GetByDwgNumbersAsync(dwgNumbers);

            var dto = new LineGroupDto
            {
                Id = group.Id,
                GroupName = group.GroupName,
                DrawingCount = group.LineGroupDrawings.Count
            };

            foreach (var link in group.LineGroupDrawings)
            {
                var drawing = drawings.FirstOrDefault(d => d.DwgNumber == link.DwgNumber);
                dto.Drawings.Add(new DrawingDto
                {
                    DwgNumber = link.DwgNumber,
                    Title = drawing?.Title,
                    DxfPath = drawing?.DxfPath,
                    Media = link.PipeLineSpec?.Media,
                    Unit = link.PipeLineSpec?.Unit,
                    Flange = link.PipeLineSpec?.Flange,
                    EndFlange = link.PipeLineSpec?.EndFlange,
                    EndLine = link.PipeLineSpec?.EndLine,
                    Nd = link.PipeLineSpec?.Nd,
                    MatchType = link.MatchType
                });
            }

            return dto;
        }

        public async Task<int> SyncGroupsAsync(IEnumerable<string> groupNames)
        {
            var existing = (await _groupRepo.GetAllAsync())
                .Select(g => g.GroupName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            int added = 0;
            foreach (var name in groupNames.Distinct())
            {
                if (string.IsNullOrWhiteSpace(name) || existing.Contains(name)) continue;
                await _groupRepo.AddAsync(new LineGroup { GroupName = name });
                added++;
            }
            return added;
        }

        public async Task<int> RunMatchingAsync()
        {
            var groups = await _groupRepo.GetAllAsync();
            var specs = await _specRepo.GetAllAsync();
            var overrides = (await _overrideRepo.GetAllAsync())
                .GroupBy(o => o.GroupName)
                .ToDictionary(x => x.Key, x => x.Select(o => o.DwgNumber).Distinct().ToList());

            await _linkRepo.DeleteAllAsync();

            var links = new List<LineGroupDrawing>();

            foreach (var group in groups)
            {
                if (overrides.TryGetValue(group.GroupName, out var dwgNumbers))
                {
                    foreach (var dwg in dwgNumbers)
                    {
                        var spec = specs.FirstOrDefault(s => s.DwgNumber == dwg);
                        links.Add(new LineGroupDrawing
                        {
                            LineGroupId = group.Id,
                            DwgNumber = dwg,
                            PipeLineSpecId = spec?.Id,
                            MatchType = "override"
                        });
                    }
                    continue;
                }

                var tokens = NameNormalizer.GetTokens(group.GroupName);
                var unit = NameNormalizer.GetUnitHint(group.GroupName);
                var groupWords = NameNormalizer.GetWords(group.GroupName);
                var candidates = new List<(int Score, PipeLineSpec Spec)>();

                foreach (var spec in specs)
                {
                    var specTokens = NameNormalizer.GetTokens(spec.Media);
                    var specWords = NameNormalizer.GetWords(spec.Media);

                    if (tokens.Count > 0 && !tokens.IsSubsetOf(specTokens)) continue;

                    if (tokens.Count == 0)
                    {
                        if (groupWords.Count == 0) continue;
                        if (groupWords.Intersect(specWords).Count() < Math.Min(2, groupWords.Count)) continue;
                    }

                    int score = groupWords.Intersect(specWords).Count();

                    if (unit.Length > 0)
                    {
                        bool unitMatch =
                            string.Equals((spec.Unit ?? "").Trim(), unit, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals((spec.EndLine ?? "").Trim(), unit, StringComparison.OrdinalIgnoreCase);
                        if (!unitMatch) continue;
                        score += 10;
                    }

                    candidates.Add((score, spec));
                }

                var seen = new HashSet<string>();
                foreach (var c in candidates.OrderByDescending(x => x.Score))
                {
                    if (!seen.Add(c.Spec.DwgNumber)) continue;
                    links.Add(new LineGroupDrawing
                    {
                        LineGroupId = group.Id,
                        DwgNumber = c.Spec.DwgNumber,
                        PipeLineSpecId = c.Spec.Id,
                        MatchType = tokens.Count > 0 ? "line" : "name"
                    });
                }
            }

            if (links.Count > 0) await _linkRepo.AddRangeAsync(links);
            return links.Count;
        }
    }
}