using System.Diagnostics.CodeAnalysis;

namespace Kesila.Updates;

public sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private readonly string[] _core;
    private readonly string[] _prerelease;
    private readonly string _text;

    private SemanticVersion(string text, string[] core, string[] prerelease) =>
        (_text, _core, _prerelease) = (text, core, prerelease);

    public bool IsPrerelease => _prerelease.Length != 0;

    public static SemanticVersion Parse(string value) => TryParse(value, out var version)
        ? version : throw new FormatException("Invalid semantic version.");

    public static bool TryParse(string? value, [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrEmpty(value)) return false;
        var plus = value.IndexOf('+');
        var precedence = plus < 0 ? value : value[..plus];
        if (plus >= 0 && !IdentifiersValid(value[(plus + 1)..].Split('.'), allowLeadingZero: true)) return false;

        var dash = precedence.IndexOf('-');
        var core = (dash < 0 ? precedence : precedence[..dash]).Split('.');
        if (core.Length != 3 || core.Any(part => !IsNumeric(part) || HasLeadingZero(part))) return false;
        var prerelease = dash < 0 ? [] : precedence[(dash + 1)..].Split('.');
        if (!IdentifiersValid(prerelease, allowLeadingZero: false)) return false;

        version = new(value, core, prerelease);
        return true;
    }

    private static bool IdentifiersValid(string[] identifiers, bool allowLeadingZero) => identifiers.All(identifier =>
        identifier.Length > 0 && identifier.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') &&
        (allowLeadingZero || !IsNumeric(identifier) || !HasLeadingZero(identifier)));

    private static bool IsNumeric(string value) => value.Length != 0 && value.All(char.IsAsciiDigit);
    private static bool HasLeadingZero(string value) => value.Length > 1 && value[0] == '0';

    private static int CompareNumeric(string left, string right) => left.Length == right.Length
        ? string.CompareOrdinal(left, right) : left.Length.CompareTo(right.Length);

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        for (var index = 0; index < _core.Length; index++)
        {
            var core = CompareNumeric(_core[index], other._core[index]);
            if (core != 0) return core;
        }

        if (IsPrerelease != other.IsPrerelease) return IsPrerelease ? -1 : 1;
        for (var index = 0; index < Math.Min(_prerelease.Length, other._prerelease.Length); index++)
        {
            var left = _prerelease[index];
            var right = other._prerelease[index];
            var leftNumeric = IsNumeric(left);
            var rightNumeric = IsNumeric(right);
            if (leftNumeric != rightNumeric) return leftNumeric ? -1 : 1;
            var part = leftNumeric ? CompareNumeric(left, right) : string.CompareOrdinal(left, right);
            if (part != 0) return part;
        }
        return _prerelease.Length.CompareTo(other._prerelease.Length);
    }

    public override string ToString() => _text;
}
