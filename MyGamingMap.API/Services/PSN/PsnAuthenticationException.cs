namespace MyGamingMap.API.Services.PSN;

public class PsnAuthenticationException : Exception
{
    public PsnAuthenticationException(string message)
        : base(message)
    {
    }

    public PsnAuthenticationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal sealed class PsnRefreshTokenRejectedException : PsnAuthenticationException
{
    public PsnRefreshTokenRejectedException()
        : base("Sony rejected the stored PSN refresh token.")
    {
    }
}
