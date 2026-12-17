namespace HardwareHub.Application.Abstractions;

public sealed class ForbiddenException(string message) : Exception(message);

public sealed class NotFoundException(string entity, object key) : Exception($"Không tìm thấy {entity} ({key}).");

public sealed class ValidationException(IReadOnlyList<string> errors) : Exception(string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
