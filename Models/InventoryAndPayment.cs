namespace MandiDirect.Models
{
    // Simple interface for payment methods
    public interface IPayment
    {
        string PaymentType { get; }
        bool ProcessPayment(decimal amount, out string message);
    }

    public class CardPayment : IPayment
    {
        public string PaymentType => "Card";

        public bool ProcessPayment(decimal amount, out string message)
        {
            if (amount <= 0)
            {
                message = "Invalid amount.";
                return false;
            }

            message = $"Demo card payment of Rs. {amount:0.00} approved. No real payment was processed.";
            return true;
        }
    }

    public class WalletPayment : IPayment
    {
        public string PaymentType => "MobileWallet";

        public bool ProcessPayment(decimal amount, out string message)
        {
            if (amount <= 0)
            {
                message = "Invalid amount.";
                return false;
            }

            message = $"Demo mobile wallet payment of Rs. {amount:0.00} approved. No real payment was processed.";
            return true;
        }
    }
}