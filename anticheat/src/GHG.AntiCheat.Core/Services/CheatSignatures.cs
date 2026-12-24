namespace GHG.AntiCheat.Core.Services;

public readonly record struct CheatMatch(string Token, bool Strong);

public static class CheatSignatures
{
    // Nombres/variantes que no deben aparecer en un módulo, archivo o proceso del juego.
    private static readonly string[] Fragments =
    {
        "cheat", "hack", "aimbot", "wallhack", "triggerbot", "multihack",
        "bhop", "esp", "inject", "xenos", "sxe", "ghost", "visuals", "chams", "glow",
        "neverlose", "gamesense", "fatality", "onetap", "pandora", "legendware",
        "nixware", "memesense", "weave", "skeet", "ev0lve", "interwebz", "primordial",
        "spirthack", "otcv3", "backtrack", "antiaim", "resolver", "nightware",
        "phantom", "predator", "vape", "sensation", "cheatloader", "cscheat"
    };

    // Marcas concretas de la biblioteca de CS 1.6 (ExLoader y otras).
    private static readonly string[] Brands =
    {
        "aimwarik", "aimware", "dopamine", "hppv4", "hppv6", "oxware",
        "interium", "exloader", "guidedhacking", "ogcheat"
    };

    // Marcas cortas: se comparan como token para no matchear "revolver" con "evol".
    private static readonly string[] ExactBrands = { "evol", "hpp", "ogc", "hvh" };

    // Fragmentos demasiado genéricos para buscar en cualquier posición: "ghost"
    // aparece dentro de "messaginghost" y generaba falsos positivos en procesos
    // legítimos de Chrome. Solo se aceptan como palabra completa o delimitada.
    private static readonly HashSet<string> DelimitedFragments = new(StringComparer.Ordinal)
    {
        "ghost", "resolver", "phantom", "predator",
        // "esp" dentro de "mDNSResponder" (Bonjour) o "responder" no es cheat.
        "esp"
    };

    public static CheatMatch? MatchKnownBrand(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        var lower = name.ToLowerInvariant();
        var compact = new string(lower.Where(char.IsLetterOrDigit).ToArray());
        var tokens = lower.Split(
            new[] { '.', '_', '-', ' ', '(', ')', '[', ']', '@', '+', ',' },
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var brand in Brands)
        {
            if (compact.Contains(brand, StringComparison.Ordinal))
                return new CheatMatch(brand, true);
        }

        foreach (var brand in ExactBrands)
        {
            if (tokens.Contains(brand, StringComparer.Ordinal))
                return new CheatMatch(brand, true);
        }

        return null;
    }

    public static CheatMatch? Match(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        var lower = name.ToLowerInvariant();
        var compact = new string(lower.Where(char.IsLetterOrDigit).ToArray());
        var tokens = lower.Split(
            new[] { '.', '_', '-', ' ', '(', ')', '[', ']', '@', '+', ',' },
            StringSplitOptions.RemoveEmptyEntries);

        // Las marcas se revisan primero para que "GuidedHacking" no quede
        // clasificado por el fragmento genérico "hack".
        foreach (var brand in Brands)
        {
            if (compact.Contains(brand, StringComparison.Ordinal))
                return new CheatMatch(brand, true);
        }

        foreach (var brand in ExactBrands)
        {
            if (tokens.Contains(brand, StringComparer.Ordinal))
                return new CheatMatch(brand, true);
        }

        foreach (var fragment in Fragments)
        {
            if (DelimitedFragments.Contains(fragment))
            {
                if (ContainsDelimited(lower, fragment))
                    return new CheatMatch(fragment, false);
                continue;
            }

            if (lower.Contains(fragment, StringComparison.Ordinal))
                return new CheatMatch(fragment, false);
        }

        return null;
    }

    private static bool ContainsDelimited(string value, string fragment)
    {
        var index = 0;
        while ((index = value.IndexOf(fragment, index, StringComparison.Ordinal)) >= 0)
        {
            var startsWord = index == 0 || !char.IsLetterOrDigit(value[index - 1]);
            var end = index + fragment.Length;
            var endsWord = end >= value.Length || !char.IsLetterOrDigit(value[end]);

            if (startsWord && endsWord) return true;
            index++;
        }

        return false;
    }

    public static bool Matches(string name) => Match(name) is not null;
}
