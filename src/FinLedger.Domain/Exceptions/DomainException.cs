namespace FinLedger.Domain.Exceptions;

public class DomainException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }

    public DomainException(int statusCode, string code, string message) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public static DomainException BadRequest(string msg) => new(400, "BAD_REQUEST", msg);
    public static DomainException Unauthorized(string msg = "Invalid username or password") => new(401, "UNAUTHORIZED", msg);
    public static DomainException Forbidden(string msg = "Forbidden") => new(403, "FORBIDDEN", msg);
    public static DomainException NotFound(string msg = "Record not found") => new(404, "NOT_FOUND", msg);
    public static DomainException RuleViolation(string msg) => new(422, "BUSINESS_RULE_VIOLATION", msg);
}