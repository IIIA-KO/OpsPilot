namespace OpsPilot.Infrastructure.Persistence.Configurations;

internal static class CheckConstraints
{
    public static string OneOf<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"))})";
}
