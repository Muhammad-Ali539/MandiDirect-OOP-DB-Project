namespace MandiDirect.Models
{
    public class HubForm
    {
        public int NodeId { get; set; }
        public string CityName { get; set; } = "";
        public string AreaName { get; set; } = "";
        public int ManagerId { get; set; }
        public string OpenTime { get; set; } = "07:00";
        public string CloseTime { get; set; } = "15:00";
        public string DaysOpen { get; set; } = "Whole Week";
    }

    public class ProduceForm
    {
        public int ProduceId { get; set; }
        public string ProduceName { get; set; } = "";
        public int CategoryId { get; set; }
        public string ImageUrl { get; set; } = "";
        public string Description { get; set; } = "";
        public decimal FarmPricePerKg { get; set; }
        public decimal RetailPricePerKg { get; set; }
    }

    public class ManagedUserForm
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Role { get; set; } = "NodeManager";
        public string CityArea { get; set; } = "";
        public string Password { get; set; } = "";
    }

    public class AnnouncementForm
    {
        public int AnnouncementId { get; set; }
        public string Title { get; set; } = "";
        public string MessageText { get; set; } = "";
        public string Audience { get; set; } = "Everyone";
    }
}
