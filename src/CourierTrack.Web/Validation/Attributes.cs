using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace CourierTrack.Web.Validation;

/// <summary>
/// Custom validation attribute: a date that is today or within the next <see cref="MaxDaysAhead"/> days.
/// Implements <see cref="IClientModelValidator"/> so the same rule also runs in the browser (see site.js).
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class BookableDateAttribute(int maxDaysAhead = 14) : ValidationAttribute, IClientModelValidator
{
    public int MaxDaysAhead { get; } = maxDaysAhead;

    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is not DateTime date) return ValidationResult.Success; // [Required] handles nulls
        var today = DateTime.Today;
        return date.Date < today || date.Date > today.AddDays(MaxDaysAhead)
            ? new ValidationResult(FormatErrorMessage(context.DisplayName), [context.MemberName!])
            : ValidationResult.Success;
    }

    public override string FormatErrorMessage(string name)
        => ErrorMessage ?? $"{name} must be between today and {MaxDaysAhead} days from now.";

    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes.TryAdd("data-val", "true");
        context.Attributes.TryAdd("data-val-bookabledate", FormatErrorMessage(context.ModelMetadata.GetDisplayName()));
        context.Attributes.TryAdd("data-val-bookabledate-max", MaxDaysAhead.ToString());
    }
}

public static class Patterns
{
    public const string Pincode = "^[1-9][0-9]{5}$";
    public const string Phone = "^[6-9][0-9]{9}$";
    public const string PincodeMessage = "Enter a valid 6-digit pincode.";
    public const string PhoneMessage = "Enter a valid 10-digit mobile number.";
}
