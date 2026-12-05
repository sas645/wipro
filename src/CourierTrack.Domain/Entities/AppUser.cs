namespace CourierTrack.Domain.Entities;

public class AppUser : Entity
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Customer;

    /// <summary>Hub the staff member / agent is posted at (null for customers and admins).</summary>
    public int? HubId { get; set; }
    public Hub? Hub { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();
}
