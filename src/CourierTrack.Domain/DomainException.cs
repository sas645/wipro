namespace CourierTrack.Domain;

/// <summary>Raised when a business rule is violated. Mapped to a friendly error by the exception filter.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>Raised when an aggregate cannot be found.</summary>
public sealed class NotFoundException(string entity, object key)
    : DomainException($"{entity} '{key}' was not found.");
