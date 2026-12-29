namespace Library.Shared;

/// <summary>Base type for expected failures. The API host maps each subtype to an HTTP status code.</summary>
public abstract class LibraryException(string message) : Exception(message);

/// <summary>The requested resource does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string resource, object key)
    : LibraryException($"{resource} '{key}' was not found.");

/// <summary>The input is malformed or incomplete (HTTP 400).</summary>
public sealed class ValidationException(string message) : LibraryException(message);

/// <summary>The input is valid but a domain rule forbids the operation (HTTP 409).</summary>
public sealed class BusinessRuleException(string code, string message) : LibraryException(message)
{
    /// <summary>Stable machine-readable code, e.g. <c>loan.limit_reached</c>.</summary>
    public string Code { get; } = code;
}
