using System.Runtime.CompilerServices;
using GregsEx;

namespace Tint.Internal.Regex;

// The compiled patterns of one rule and anchor variant over a GregsEx OnigurumaScanner (vscode-textmate's
// CompiledRule): the earliest match wins, the first pattern on a tie, a search that runs out of work counts as no
// match. Owned by one tokenizer: OnigurumaScanner keeps its matcher and capture buffers and is not thread-safe.
internal sealed class RuleScanner
{
    private readonly int[] _ruleIds;
    private readonly int _invalidIndex = -1;
    private readonly string? _invalidError;
    private readonly OnigurumaScanner _scanner;

    public RuleScanner(CompiledRegex[] patterns, int[] ruleIds)
    {
        _ruleIds = ruleIds;
        var compiled = new OnigurumaPattern[patterns.Length];
        for (var i = 0; i < patterns.Length; i++)
        {
            var pattern = patterns[i];
            compiled[i] = pattern.Pattern;
            if (pattern.Error is { } error && _invalidIndex < 0)
            {
                _invalidIndex = i;
                _invalidError = error;
            }
        }

        _scanner = new OnigurumaScanner(compiled);
    }

    public ReadOnlySpan<RegexCapture> Captures => _scanner.Captures;

    public long LimitExceededCount => _scanner.LimitExceededCount;

    // Searches line[..length] from start, a span over the tokenizer's reused line buffer: passing lineVersion lets the
    // scanner keep what its walks learned of each pattern across searches of the same line (docs/design.md section 5.6).
    [MethodImpl(Jit.FullOpts)]
    public bool FindNextMatch(ReadOnlySpan<char> line, int length, long lineVersion, int start, out int ruleId)
    {
        var found = _scanner.FindNextMatch(line.Slice(0, length), lineVersion, start, out var index);
        if (_invalidIndex >= 0 && (!found || index > _invalidIndex || _scanner.Captures[0].Index > start))
        {
            // The patterns are searched in order up to a match at the start, as Onigwrap does: this search reached
            // the invalid one.
            throw new TintGrammarException(_invalidError!);
        }

        ruleId = found ? _ruleIds[index] : 0;
        return found;
    }
}
