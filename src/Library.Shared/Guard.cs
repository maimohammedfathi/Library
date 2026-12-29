namespace Library.Shared;

/// <summary>Guard clauses used by domain factories to protect their invariants.</summary>
public static class Guard
{
    public static string NotEmpty(string? value, string name, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ValidationException($"{name} is required.");

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new ValidationException($"{name} must be at most {maxLength} characters.");

        return trimmed;
    }

    public static string Email(string? value, string name = "Email")
    {
        var email = NotEmpty(value, name);
        if (!email.Contains('@', StringComparison.Ordinal) || email.StartsWith('@') || email.EndsWith('@'))
            throw new ValidationException($"{name} is not a valid email address.");

        return email.ToLowerInvariant();
    }

    public static int Positive(int value, string name)
        => value > 0 ? value : throw new ValidationException($"{name} must be greater than zero.");

    public static int NotNegative(int value, string name)
        => value >= 0 ? value : throw new ValidationException($"{name} cannot be negative.");

    public static decimal NotNegative(decimal value, string name)
        => value >= 0 ? value : throw new ValidationException($"{name} cannot be negative.");

    public static Guid NotEmpty(Guid value, string name)
        => value != Guid.Empty ? value : throw new ValidationException($"{name} is required.");

    public static TEnum Defined<TEnum>(TEnum value, string name) where TEnum : struct, Enum
        => Enum.IsDefined(value) ? value : throw new ValidationException($"{name} has an invalid value '{value}'.");
}
