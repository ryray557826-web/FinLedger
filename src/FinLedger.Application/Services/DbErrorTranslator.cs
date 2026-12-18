using Microsoft.EntityFrameworkCore;
using System.Text;

namespace FinLedger.Application.Services;

public static class DbErrorTranslator
{
    public static string ToFriendlyMessage(DbUpdateException ex)
    {
        var inner = ex.InnerException;
        if (inner == null) return "A database error occurred. Please try again.";

        var msg = inner.Message ?? "";
        bool Has(string s) => msg.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
        // SQL Server common unique constraint violation numbers: 2601, 2627
        // SQLite: constraint failed
        if (Has("UNIQUE") || Has("duplicate key") || (Has("constraint") && Has("UNIQUE")) || inner.GetType().Name.Contains("Sqlite"))
        {
            if (Has("PeriodName"))
                return "A fiscal period with this name already exists. Please choose a different name.";
            if (Has("UserName"))
                return "This username already exists. Please choose a different username.";
            if (Has("DepartmentCode"))
                return "A department with this code already exists.";
            if (Has("AccountCode"))
                return "An account with this code already exists.";
            if (Has("TaxCode"))
                return "A tax code with this code already exists.";
            if (Has("EntryNumber"))
                return "A journal entry with this number already exists.";
            if (Has("InvoiceNumber"))
                return "An invoice with this number already exists.";
            if (Has("CustomerCode"))
                return "A customer with this code already exists.";
            return "A record with the same unique value already exists. Please correct it.";
        }
        if (Has("FOREIGN KEY") || Has("FOREIGNKEY"))
            return "Related record is missing or in use. Please verify your selections.";
        if (Has("DELETE") && Has("REFERENCE"))
            return "This record cannot be deleted because it is referenced by other records.";

        return "A database error occurred while saving. Please try again.";
    }

    public static void LogError(Exception ex)
    {
        AppLogger.LogError(ex, "Database");
    }
}
