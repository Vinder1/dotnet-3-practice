namespace RegistrationCoreService.Extensions;

public static class HttpContextExtensions
{
    public static string GetBearerToken(this HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();

        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header["Bearer ".Length..]
            : header;
    }
}
