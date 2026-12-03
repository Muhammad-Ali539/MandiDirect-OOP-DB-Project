namespace MandiDirect.Models
{
    public class User
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Role { get; set; } = "";

        public virtual string GetHomePage()
        {
            return "/Account/Login";
        }
    }

    public class Admin : User
    {
        public Admin() { Role = "Admin"; }
        public override string GetHomePage() => "/Mandi/AdminDashboard";
    }

    public class Zameendar : User
    {
        public Zameendar() { Role = "Zameendar"; }
        public override string GetHomePage() => "/Mandi/ZameendarDashboard";
    }

    public class NodeManager : User
    {
        public NodeManager() { Role = "NodeManager"; }
        public override string GetHomePage() => "/Mandi/NodeManagerDashboard";
    }

    public class Customer : User
    {
        public Customer() { Role = "Customer"; }
        public override string GetHomePage() => "/Mandi/CustomerDashboard";
    }
}