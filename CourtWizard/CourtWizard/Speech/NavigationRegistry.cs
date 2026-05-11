using System.Text;
using Microsoft.Extensions.Logging;

namespace CourtWizard.Speech;

/// <summary>
/// Navigation registry that discovers Shell routes at runtime.
/// Page descriptions help IChatClient reason about navigation intents.
/// </summary>
public class NavigationRegistry : INavigationRegistry
{
    private readonly ILogger<NavigationRegistry> _logger;
    private readonly List<NavigationDestination> _destinations = new();
    private bool _isInitialized;

    // Page descriptions for AI reasoning - keyed by route name
    // Includes both Shell visual hierarchy routes AND globally registered routes
    private static readonly Dictionary<string, PageDescription> PageDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        // === Shell Tab Bar Routes (visual hierarchy) ===
        ["advisor"] = new PageDescription(
            "Advisor",
            "Communicate with your wizard council to seek knowledge.",
            ["advisor", "advice", "council"],
            ["advice"],
            IsShellRoute: true
        ),
        ["arcane lens"] = new PageDescription(
            "Arcane Lens",
            "Have the wise wizards from the sky inform explain what you are looking at.",
            ["arcane", "cloud base sourcery"],
            ["arcane"],
            IsShellRoute: true
        ),
        ["quests"] = new PageDescription(
            "Quests",
            "Have a wise elder send you on a magical quest.",
            ["quest", "giver", "elder"],
            ["quest", "elder"],
            IsShellRoute: true
        ),
        ["heralds eye"] = new PageDescription(
            "Heralds Eye",
            "Summon a local wizard to unshrowd the mystery before you.",
            ["herald", "local"],
            ["herald", "eye"],
            IsShellRoute: true
        )
    };

    public NavigationRegistry(ILogger<NavigationRegistry> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Discovers and registers routes from Shell and global route registry.
    /// Call this after Shell is initialized.
    /// </summary>
    private void DiscoverRoutes()
    {
        if (_isInitialized)
        {
            return;
        }

        _destinations.Clear();

        // Add all known routes from our descriptions dictionary
        // This includes both Shell routes and globally registered routes
        foreach (var kvp in PageDescriptions)
        {
            var route = kvp.Key;
            var desc = kvp.Value;
            
            // Use absolute route format for Shell routes, relative for global routes
            var fullRoute = desc.IsShellRoute ? $"//{route}" : route;

            var destination = new NavigationDestination
            {
                Route = fullRoute,
                DisplayName = desc.DisplayName,
                Description = desc.Description,
                Aliases = desc.Aliases.ToList(),
                Keywords = desc.Keywords.ToList()
            };

            _destinations.Add(destination);
            _logger.LogDebug("Registered route: {Route} ({Title})", fullRoute, desc.DisplayName);
        }

        _isInitialized = true;
        _logger.LogInformation("Registered {Count} navigation routes", _destinations.Count);
    }

    public IReadOnlyList<NavigationDestination> GetDestinations()
    {
        if (!_isInitialized)
        {
            DiscoverRoutes();
        }

        return _destinations.AsReadOnly();
    }

    public NavigationDestination? FindDestination(string nameOrAlias)
    {
        if (!_isInitialized)
        {
            DiscoverRoutes();
        }

        if (string.IsNullOrWhiteSpace(nameOrAlias))
        {
            return null;
        }

        var normalized = nameOrAlias.ToLowerInvariant().Trim();

        // First try exact route match
        var byRoute = _destinations.FirstOrDefault(d =>
            d.Route.Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
            d.Route.Equals($"//{normalized}", StringComparison.OrdinalIgnoreCase) ||
            d.Route.TrimStart('/').Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (byRoute != null) return byRoute;

        // Try display name
        var byName = _destinations.FirstOrDefault(d =>
            d.DisplayName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (byName != null) return byName;

        // Try aliases (exact match)
        var byAlias = _destinations.FirstOrDefault(d =>
            d.Aliases.Any(a => a.Equals(normalized, StringComparison.OrdinalIgnoreCase)));
        if (byAlias != null) return byAlias;

        // Try partial match on aliases
        var byPartial = _destinations.FirstOrDefault(d =>
            d.Aliases.Any(a => a.Contains(normalized, StringComparison.OrdinalIgnoreCase) ||
                              normalized.Contains(a, StringComparison.OrdinalIgnoreCase)));

        return byPartial;
    }

    public string GetDestinationsDescription()
    {
        if (!_isInitialized)
        {
            DiscoverRoutes();
        }

        var sb = new StringBuilder();
        sb.AppendLine("Available pages in the app:");
        sb.AppendLine();

        foreach (var dest in _destinations)
        {
            sb.AppendLine($"- **{dest.DisplayName}** (route: {dest.Route})");
            sb.AppendLine($"  {dest.Description}");
            sb.AppendLine($"  Voice aliases: {string.Join(", ", dest.Aliases.Take(5))}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private record PageDescription(
        string DisplayName,
        string Description, 
        string[] Aliases, 
        string[] Keywords,
        bool IsShellRoute = false);
}
