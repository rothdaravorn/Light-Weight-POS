namespace LightWeightPOS.Application.Common;

/// <summary>Result for application-service operations with user-correctable errors.</summary>
public class OperationResult
{
    protected OperationResult(bool succeeded, IReadOnlyDictionary<string, string[]> errors)
    {
        Succeeded = succeeded;
        Errors = errors;
    }

    public bool Succeeded { get; }
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public static OperationResult Success() => new(true, EmptyErrors);

    public static OperationResult Failure(string field, string message)
        => new(false, new Dictionary<string, string[]> { [field] = [message] });

    public static OperationResult Failure(IReadOnlyDictionary<string, string[]> errors)
        => new(false, errors);

    public static OperationResult Failure(IEnumerable<string> messages)
    {
        var list = messages.Where(m => !string.IsNullOrWhiteSpace(m)).ToArray();
        return new(false, new Dictionary<string, string[]> { [string.Empty] = list.Length == 0 ? ["The operation failed."] : list });
    }

    protected static readonly IReadOnlyDictionary<string, string[]> EmptyErrors =
        new Dictionary<string, string[]>();
}

public sealed class OperationResult<T> : OperationResult
{
    private OperationResult(bool succeeded, T? value, IReadOnlyDictionary<string, string[]> errors)
        : base(succeeded, errors)
    {
        Value = value;
    }

    public T? Value { get; }

    public static OperationResult<T> Success(T value) => new(true, value, EmptyErrors);

    public new static OperationResult<T> Failure(string field, string message)
        => new(false, default, new Dictionary<string, string[]> { [field] = [message] });

    public new static OperationResult<T> Failure(IReadOnlyDictionary<string, string[]> errors)
        => new(false, default, errors);
}
