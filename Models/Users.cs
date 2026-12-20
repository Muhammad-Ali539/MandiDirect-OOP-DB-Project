namespace MandiDirect.Models
{
    public class User
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Role { get; set; } = "";
        public string CityArea { get; set; } = "Lahore - Model Town";

        public virtual string GetHomePage()
        {
            return "/Mandi/Dashboard";
        }
    }

    public class Admin : User
    {
        public Admin() { Role = "Admin"; }
        public override string GetHomePage() => "/Mandi/Dashboard";
    }

    public class Zameendar : User
    {
        public Zameendar() { Role = "Zameendar"; }
        public string FarmLocation { get; set; } = "";
        public string ProduceTypes { get; set; } = "";
        public int YearsFarmingExperience { get; set; }
        public override string GetHomePage() => "/Mandi/Dashboard";
    }

    public class NodeManager : User
    {
        public NodeManager() { Role = "NodeManager"; }
        public override string GetHomePage() => "/Mandi/Dashboard";
    }

    public class Customer : User
    {
        public Customer() { Role = "Customer"; }
        public override string GetHomePage() => "/Mandi/Dashboard";
    }
}