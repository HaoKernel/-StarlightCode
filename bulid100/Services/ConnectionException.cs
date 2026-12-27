namespace StarlightCode.Services;

public sealed class ConnectionException : Exception
{
    public ConnectionException(string message, Exception? inner = null) : base(message, inner)
    {
    }

    public static string Describe(Exception ex, string apiKey)
    {
        string message = ex is ConnectionException ? ex.Message : ex.Message;
        if (!string.IsNullOrEmpty(apiKey))
        {
            message = message.Replace(apiKey, "[已隐藏]", StringComparison.Ordinal);
        }
        return message;
    }
}
