using FixPilot.Domain;

namespace FixPilot.API.Services;

public static class ServiceCategoryClassifier
{
    public static (string Category, RequestPriority Priority, string Summary, double? Confidence) Classify(
        string title,
        string description,
        IReadOnlyList<ServiceCategory> categories)
    {
        var text = $"{title} {description}".ToLowerInvariant();
        var (categoryKey, priority) = text switch
        {
            var value when value.Contains("server") || value.Contains("database") =>
                ("infrastructure", RequestPriority.Critical),
            var value when value.Contains("network") || value.Contains("internet") || value.Contains("wifi") =>
                ("network", RequestPriority.High),
            var value when value.Contains("air") || value.Contains("hvac") || value.Contains("temperature") =>
                ("hvac", RequestPriority.Medium),
            var value when value.Contains("camera") || value.Contains("security") =>
                ("security", RequestPriority.Medium),
            _ => (string.Empty, RequestPriority.Medium)
        };

        var category = categories.FirstOrDefault(item =>
            item.Name.Contains(categoryKey, StringComparison.OrdinalIgnoreCase));
        category ??= categories.FirstOrDefault(item =>
            text.Contains(item.Name, StringComparison.OrdinalIgnoreCase));
        category ??= categories.FirstOrDefault(item =>
            item.Name.Contains("general", StringComparison.OrdinalIgnoreCase));
        var categoryName = category?.Name ?? "General";

        return (categoryName, priority,
            $"Rule-based suggestion: {categoryName}, {priority.ToString().ToLowerInvariant()} priority. Staff review is required.",
            null);
    }
}
