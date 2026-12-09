using System.Text.RegularExpressions;

namespace ISO_Viewer.Utilities
{
    public static class NameNormalizer
    {
        private static readonly Regex CipToken = new Regex(
            @"CIP[-_ ]?(?:(R|S)[-_ ]?)?(\d+(?:\.\d+)?)(?:[-_ ]?(R|S))?",
            RegexOptions.IgnoreCase);

        private static readonly Regex UnitRegex = new Regex(
            @"\(\s*UNIT[-_ ]*([0-9]+[A-Z]?)\s*\)",
            RegexOptions.IgnoreCase);

        private static readonly Regex BracketText = new Regex(@"\(.*?\)");
        private static readonly Regex WordRegex = new Regex(@"[A-Z]{3,}");
        private static readonly string[] IgnoredWords = { "CIP", "THE", "AND", "FOR", "UNIT" };

        // "CIP-54-R_ CIP-03-R (UNIT-210)"  ->  { "CIP-54-R", "CIP-03-R" }
        public static HashSet<string> GetTokens(string? text)
        {
            var result = new HashSet<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            foreach (Match m in CipToken.Matches(text.Replace('_', ' ')))
            {
                string suffix = (m.Groups[1].Value + m.Groups[3].Value).ToUpper();
                string number = m.Groups[2].Value;
                if (!number.Contains('.')) number = number.PadLeft(2, '0');

                result.Add(suffix.Length > 0 ? $"CIP-{number}-{suffix}" : $"CIP-{number}");
            }
            return result;
        }

        // "CIP-54-R (UNIT204B)"  ->  "204B"
        public static string GetUnitHint(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var m = UnitRegex.Match(text);
            return m.Success ? m.Groups[1].Value.ToUpper() : string.Empty;
        }

        // "SOFT WATER (UNIT-213)"  ->  { "SOFT", "WATER" }
        public static HashSet<string> GetWords(string? text)
        {
            var result = new HashSet<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            string clean = BracketText.Replace(text, " ").ToUpper();
            foreach (Match m in WordRegex.Matches(clean))
            {
                if (!IgnoredWords.Contains(m.Value)) result.Add(m.Value);
            }
            return result;
        }
    }
}