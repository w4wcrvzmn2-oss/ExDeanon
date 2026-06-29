namespace ExDeanon.Services;

public static class ProductKeyHelper
{
    public static string FromCodeOrName(string? productCode, string productName)
        => (productName ?? string.Empty).Trim();
}
