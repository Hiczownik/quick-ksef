namespace QuickKsef.Domain.Common;

/// <summary>Collects field-level validation messages so a form can show all problems at once.</summary>
public sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public bool Any => _errors.Count > 0;

    /// <summary>Number of messages so far, to tell whether a step added any.</summary>
    public int Count => _errors.Values.Sum(messages => messages.Count);

    public bool Contains(string field) => _errors.ContainsKey(field);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            messages = [];
            _errors[field] = messages;
        }

        messages.Add(message);
    }

    /// <summary>Adds the errors of another validation, e.g. a nested address.</summary>
    public void Merge(Error error)
    {
        if (error.Details is null)
        {
            return;
        }

        foreach (var (field, messages) in error.Details)
        {
            foreach (var message in messages)
            {
                Add(field, message);
            }
        }
    }

    public void Require(string field, string? value, string label, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(field, $"{label} is required.");
        }
        else if (value.Length > maxLength)
        {
            Add(field, $"{label} can have at most {maxLength} characters.");
        }
    }

    public Error ToError(string code, string message) => new(
        code,
        message,
        ErrorType.Validation,
        _errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
}
