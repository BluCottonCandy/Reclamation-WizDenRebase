using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._ReclamationProject.Speech;

public sealed partial class FrenchieAccentSystem : RelayAccentSystem<FrenchieAccentComponent>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency]
    private ReplacementAccentSystem _replacement = default!;

    private static readonly Regex RegexThe = new(@"\bthe\b", RegexOptions.IgnoreCase);
    private static readonly Regex RegexThis = new(@"\bthis\b", RegexOptions.IgnoreCase);
    private static readonly Regex RegexThat = new(@"\bthat\b", RegexOptions.IgnoreCase);
    private static readonly Regex RegexThere = new(@"\bthere\b", RegexOptions.IgnoreCase);
    private static readonly Regex RegexThey = new(@"\bthey\b", RegexOptions.IgnoreCase);

    private static readonly Regex RegexThSoft = new(@"th", RegexOptions.IgnoreCase);
    private static readonly Regex RegexHStart = new(@"\bh", RegexOptions.IgnoreCase);
    private static readonly Regex RegexIng = new(@"ing\b", RegexOptions.IgnoreCase);
    private static readonly Regex RegexR = new(@"r", RegexOptions.IgnoreCase);


    public override string Accentuate(string message, Entity<FrenchieAccentComponent>? ent = null)
    {
        var random = ent.HasValue
            ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Value))
            : _random;
        var words = message.Split(' ');
        var accentuatedWords = new List<string>();

        foreach (var word in words)
        {
            // Apply FTL dictionary replacements first.
            var accentuatedWord = _replacement.ApplyReplacements(word, "Frenchie", ent?.Owner);

            // If the word was not replaced by the dictionary, apply Frenchie-style phonetics.
            if (accentuatedWord == word)
            {
                accentuatedWord = ApplyRegexReplacements(accentuatedWord);
            }

            accentuatedWords.Add(accentuatedWord);
        }

        var result = string.Join(" ", accentuatedWords);

        // Add occasional Frenchie filler to the END of the sentence.
        var roll = random.NextDouble();

        if (roll < 0.03)
        {
            result += ", oui";
        }
        else if (roll < 0.06)
        {
            result += ", mon ami";
        }
        else if (roll < 0.09)
        {
            result += ", n'est-ce pas";
        }

        return result;
    }

    private string ApplyRegexReplacements(string word)
    {
        // Common Frenchie-accent word sounds.
        word = RegexThe.Replace(word, "ze");
        word = RegexThis.Replace(word, "zis");
        word = RegexThat.Replace(word, "zat");
        word = RegexThere.Replace(word, "zere");
        word = RegexThey.Replace(word, "zey");

        // General sound changes.
        word = RegexThSoft.Replace(word, "z");
        word = RegexHStart.Replace(word, "'");
        word = RegexIng.Replace(word, "eeng");

        // Light Frenchie-style rhotic flavor.
        word = RegexR.Replace(word, "rr");

        return word;
    }
}
