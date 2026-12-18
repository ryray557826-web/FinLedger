namespace FinLedger.Maui;

/// <summary>
/// Centralized validation helpers for MAUI forms to ensure consistent error messages and validation logic.
/// </summary>
public static class MauiValidationHelper
{
    /// <summary>
    /// Validates that a string field is not null or whitespace.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidateRequired(string? value, string fieldName, out string errorMessage)
    {
        errorMessage = "";
        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = $"{fieldName} is required.";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Validates that a string can be parsed as a decimal and is within a range.
    /// </summary>
    /// <param name="value">The string value to parse.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="minValue">Minimum allowed value (inclusive). Pass null for no minimum.</param>
    /// <param name="maxValue">Maximum allowed value (inclusive). Pass null for no maximum.</param>
    /// <param name="result">Output decimal if valid.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidateDecimal(
        string? value, 
        string fieldName, 
        out decimal result,
        out string errorMessage,
        decimal? minValue = null, 
        decimal? maxValue = null)
    {
        errorMessage = "";
        result = 0;

        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = $"{fieldName} is required.";
            return false;
        }

        if (!decimal.TryParse(value.Trim(), out var parsed))
        {
            errorMessage = $"{fieldName} must be a valid decimal number.";
            return false;
        }

        if (minValue.HasValue && parsed < minValue.Value)
        {
            errorMessage = $"{fieldName} must be at least {minValue.Value}.";
            return false;
        }

        if (maxValue.HasValue && parsed > maxValue.Value)
        {
            errorMessage = $"{fieldName} must not exceed {maxValue.Value}.";
            return false;
        }

        result = parsed;
        return true;
    }

    /// <summary>
    /// Validates that a string can be parsed as a decimal and is greater than or equal to zero.
    /// </summary>
    /// <param name="value">The string value to parse.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="result">Output decimal if valid.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidateNonNegativeDecimal(
        string? value,
        string fieldName,
        out decimal result,
        out string errorMessage)
    {
        return ValidateDecimal(value, fieldName, out result, out errorMessage, minValue: 0);
    }

    /// <summary>
    /// Validates that a string can be parsed as a decimal and is greater than zero.
    /// </summary>
    /// <param name="value">The string value to parse.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="result">Output decimal if valid.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidatePositiveDecimal(
        string? value,
        string fieldName,
        out decimal result,
        out string errorMessage)
    {
        if (!ValidateDecimal(value, fieldName, out result, out errorMessage, minValue: 0))
            return false;

        if (result <= 0)
        {
            errorMessage = $"{fieldName} must be greater than 0.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Validates that a picker has a valid selection (SelectedIndex >= 0).
    /// </summary>
    /// <param name="selectedIndex">The SelectedIndex of the picker.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidatePickerSelection(int selectedIndex, string fieldName, out string errorMessage)
    {
        errorMessage = "";
        if (selectedIndex < 0)
        {
            errorMessage = $"Select a {fieldName}.";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Validates that a date is in a valid range.
    /// </summary>
    /// <param name="dateValue">The date to validate.</param>
    /// <param name="fieldName">The display name of the field for error messages.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <param name="minDate">Minimum allowed date (inclusive). Pass null for no minimum.</param>
    /// <param name="maxDate">Maximum allowed date (inclusive). Pass null for no maximum.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidateDate(
        DateTime? dateValue,
        string fieldName,
        out string errorMessage,
        DateTime? minDate = null,
        DateTime? maxDate = null)
    {
        errorMessage = "";

        if (dateValue == null || dateValue == DateTime.MinValue)
        {
            errorMessage = $"{fieldName} is required.";
            return false;
        }

        if (minDate.HasValue && dateValue < minDate.Value)
        {
            errorMessage = $"{fieldName} cannot be before {minDate.Value:yyyy-MM-dd}.";
            return false;
        }

        if (maxDate.HasValue && dateValue > maxDate.Value)
        {
            errorMessage = $"{fieldName} cannot be after {maxDate.Value:yyyy-MM-dd}.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Validates that issue date is earlier than or equal to due date.
    /// </summary>
    /// <param name="issueDate">The issue/invoice date.</param>
    /// <param name="dueDate">The due date.</param>
    /// <param name="errorMessage">Output error message if validation fails.</param>
    /// <returns>True if valid, false otherwise.</returns>
    public static bool ValidateDateOrdering(
        DateTime issueDate,
        DateTime dueDate,
        out string errorMessage)
    {
        errorMessage = "";
        if (issueDate > dueDate)
        {
            errorMessage = "Issue date must be on or before due date.";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Formats validation error messages with a prefix for display in UI.
    /// </summary>
    /// <param name="message">The validation error message.</param>
    /// <returns>Formatted error message.</returns>
    public static string FormatErrorMessage(string message)
    {
        return string.IsNullOrWhiteSpace(message) ? "Validation error." : message;
    }
}
