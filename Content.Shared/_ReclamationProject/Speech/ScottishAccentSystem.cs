using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._ReclamationProject.Speech;

public sealed partial class ScottishAccentSystem : RelayAccentSystem<ScottishAccentComponent>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency]
    private ReplacementAccentSystem _replacement = default!;

    private static readonly Regex RegexCh = new(@"ch", RegexOptions.IgnoreCase);
    private static readonly Regex RegexShch = new(@"shch", RegexOptions.IgnoreCase);
    private static readonly Regex RegexZh = new(@"zh", RegexOptions.IgnoreCase);
    private static readonly Regex RegexE = new(@"e", RegexOptions.IgnoreCase);
    private static readonly Regex RegexY = new(@"y", RegexOptions.IgnoreCase);
    private static readonly Regex RegexA = new(@"a", RegexOptions.IgnoreCase);


    public override string Accentuate(string message, Entity<ScottishAccentComponent>? ent = null)
    {
        var random = ent.HasValue
            ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Value))
            : _random;
        var words = message.Split(' ');
        var accentuatedWords = new List<string>();

        foreach (var word in words)
        {
            // Apply dictionary replacements.
            var accentuatedWord = _replacement.ApplyReplacements(word, "reclamationScottish", ent?.Owner);

            // If the word was not replaced by the dictionary, apply regex replacements.
            if (accentuatedWord == word)
            {
                accentuatedWord = ApplyRegexReplacements(accentuatedWord);
            }

            // Add random Americanisms.
            if (random.NextDouble() < 0.01)
            {
                accentuatedWord += " yo";
            }
            else if (random.NextDouble() < 0.01)
            {
                accentuatedWord += " man";
            }

            accentuatedWords.Add(accentuatedWord);
        }

        return string.Join(" ", accentuatedWords);
    }

    private string ApplyRegexReplacements(string word)
    {
        word = RegexCh.Replace(word, "tsh");
        word = RegexShch.Replace(word, "sh");
        word = RegexZh.Replace(word, "dzh");
        word = RegexE.Replace(word, "'e");
        word = RegexY.Replace(word, "i");
        word = RegexA.Replace(word, "e");
        return word;
    }
}
