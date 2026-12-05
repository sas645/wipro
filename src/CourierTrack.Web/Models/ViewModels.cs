using System.ComponentModel.DataAnnotations;
using CourierTrack.Application;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using CourierTrack.Web.Validation;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Models;

public class LoginViewModel
{
    [Required, EmailAddress, Display(Name = "Work email")]
    public string Email { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class RegisterViewModel
{
    [Required, StringLength(120, MinimumLength = 3), Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(160)]
    [Remote("EmailAvailable", "Account", ErrorMessage = "This email is already registered.")]
    public string Email { get; set; } = string.Empty;

    [Required, RegularExpression(Patterns.Phone, ErrorMessage = Patterns.PhoneMessage)]
    public string Phone { get; set; } = string.Empty;

    [Required, StringLength(64, MinimumLength = 8), DataType(DataType.Password)]
    [RegularExpression(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*\d).+$", ErrorMessage = "Use upper and lower case letters and a number.")]
    public string Password { get; set; } = string.Empty;

    [Required, Compare(nameof(Password), ErrorMessage = "Passwords do not match."), DataType(DataType.Password), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ParcelViewModel
{
    [Required, StringLength(200), Display(Name = "Contents")]
    public string Description { get; set; } = "Documents";

    [Range(0.05, 50, ErrorMessage = "Weight must be 0.05 – 50 kg.")]
    [Display(Name = "Weight (kg)")]
    public decimal WeightKg { get; set; } = 0.5m;

    [Range(1, 150)] [Display(Name = "Length (cm)")] public decimal LengthCm { get; set; } = 20;
    [Range(1, 150)] [Display(Name = "Width (cm)")] public decimal WidthCm { get; set; } = 15;
    [Range(1, 150)] [Display(Name = "Height (cm)")] public decimal HeightCm { get; set; } = 10;
}

/// <summary>
/// Booking form. Field rules use Data Annotations (client + server), the remote check asks the server
/// whether a pincode is serviceable, and cross-field rules live in <see cref="Validate"/> (IValidatableObject).
/// </summary>
public class BookShipmentViewModel : IValidatableObject
{
    [Required, StringLength(120), Display(Name = "Sender name")]
    public string SenderName { get; set; } = string.Empty;

    [Required, RegularExpression(Patterns.Phone, ErrorMessage = Patterns.PhoneMessage), Display(Name = "Sender phone")]
    public string SenderPhone { get; set; } = string.Empty;

    [Required, StringLength(300, MinimumLength = 10), Display(Name = "Pickup address")]
    public string SenderAddress { get; set; } = string.Empty;

    [Required, RegularExpression(Patterns.Pincode, ErrorMessage = Patterns.PincodeMessage), Display(Name = "Pickup pincode")]
    [Remote("Serviceable", "Shipments", ErrorMessage = "We don't pick up from this pincode yet.")]
    public string SenderPincode { get; set; } = string.Empty;

    [Required, StringLength(120), Display(Name = "Receiver name")]
    public string ReceiverName { get; set; } = string.Empty;

    [Required, RegularExpression(Patterns.Phone, ErrorMessage = Patterns.PhoneMessage), Display(Name = "Receiver phone")]
    public string ReceiverPhone { get; set; } = string.Empty;

    [Required, StringLength(300, MinimumLength = 10), Display(Name = "Delivery address")]
    public string ReceiverAddress { get; set; } = string.Empty;

    [Required, RegularExpression(Patterns.Pincode, ErrorMessage = Patterns.PincodeMessage), Display(Name = "Delivery pincode")]
    [Remote("Serviceable", "Shipments", ErrorMessage = "We don't deliver to this pincode yet.")]
    public string ReceiverPincode { get; set; } = string.Empty;

    [Display(Name = "Service")]
    public ServiceLevel ServiceLevel { get; set; } = ServiceLevel.Standard;

    [Range(0, 500000), DataType(DataType.Currency), Display(Name = "Declared value (₹)")]
    public decimal DeclaredValue { get; set; }

    [Display(Name = "Insure this shipment")]
    public bool IsInsured { get; set; }

    [Required, DataType(DataType.Date), Display(Name = "Pickup date")]
    [BookableDate(14)]
    public DateTime PickupDate { get; set; } = DateTime.Today.AddDays(1);

    public List<ParcelViewModel> Parcels { get; set; } = [new()];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SenderPhone == ReceiverPhone && !string.IsNullOrEmpty(SenderPhone))
            yield return new ValidationResult("Sender and receiver phone numbers must be different.", [nameof(ReceiverPhone)]);

        if (IsInsured && DeclaredValue < 500)
            yield return new ValidationResult("Insurance needs a declared value of at least ₹500.", [nameof(DeclaredValue)]);

        if (ServiceLevel == ServiceLevel.SameDay && SenderPincode.Length == 6 && ReceiverPincode.Length == 6 && SenderPincode[..3] != ReceiverPincode[..3])
            yield return new ValidationResult("Same-day is only available within the same city.", [nameof(ServiceLevel)]);

        if (Parcels.Count is 0 or > 10)
            yield return new ValidationResult("A shipment can have between 1 and 10 parcels.", [nameof(Parcels)]);

        if (Parcels.Sum(p => p.WeightKg) > 150)
            yield return new ValidationResult("Total weight cannot exceed 150 kg – please book freight.", [nameof(Parcels)]);
    }

    public BookShipmentCommand ToCommand(int customerId) => new(
        customerId, SenderName, SenderPhone, SenderAddress, SenderPincode,
        ReceiverName, ReceiverPhone, ReceiverAddress, ReceiverPincode,
        ServiceLevel, DeclaredValue, IsInsured, PickupDate, ToParcels());

    public IReadOnlyList<ParcelInput> ToParcels()
        => Parcels.Select(p => new ParcelInput(p.Description, p.WeightKg, p.LengthCm, p.WidthCm, p.HeightCm)).ToList();
}

public class RescheduleViewModel
{
    [Required] public string AwbNumber { get; set; } = string.Empty;

    [Required, DataType(DataType.Date), BookableDate(7), Display(Name = "New delivery date")]
    public DateTime Date { get; set; } = DateTime.Today.AddDays(1);

    public DeliverySlot Slot { get; set; } = DeliverySlot.Morning;
}

public class ScanViewModel
{
    [Required, RegularExpression("^[Cc][Tt][0-9]{10}$", ErrorMessage = "AWB is CT followed by 10 digits.")]
    public string AwbNumber { get; set; } = string.Empty;

    [Required] public int HubId { get; set; }
    public ScanType ScanType { get; set; } = ScanType.HubInbound;
    [StringLength(250)] public string? Remarks { get; set; }
}

public class AttemptViewModel : IValidatableObject
{
    [Required] public string AwbNumber { get; set; } = string.Empty;
    public AttemptOutcome Outcome { get; set; } = AttemptOutcome.Delivered;
    public FailureReason? Reason { get; set; }
    [StringLength(300)] public string? Notes { get; set; }
    public IFormFile? ProofPhoto { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Outcome == AttemptOutcome.Failed && Reason is null)
            yield return new ValidationResult("Pick a reason for the failed attempt.", [nameof(Reason)]);
        if (ProofPhoto is { Length: > 5 * 1024 * 1024 })
            yield return new ValidationResult("Photo must be under 5 MB.", [nameof(ProofPhoto)]);
    }
}

public record TrackPageModel(string? Awb, TrackingView? Result, IReadOnlyList<string> Recent);

public record DashboardViewModel(DashboardStats Stats, IReadOnlyList<Shipment> Recent, IReadOnlyList<Hub> Hubs);

public record FailedReportViewModel(DateTime From, DateTime To, int? HubId, IReadOnlyList<FailedDeliveryRow> Rows, IReadOnlyList<Hub> Hubs);
