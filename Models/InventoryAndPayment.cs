using System;

namespace MandiDirect.Models
{
    // Encapsulation example: private field protected by validation methods
    public class StockItem
    {
        private decimal _availableKg;

        public int ProduceId { get; set; }
        public string ProduceName { get; set; } = "";
        public string CategoryName { get; set; } = "";
        public decimal RetailPricePerKg { get; set; }

        public decimal AvailableKg
        {
            get { return _availableKg; }
        }

        public StockItem(int produceId, string produceName, decimal initialKg)
        {
            if (initialKg < 0)
            {
                throw new ArgumentException("Stock cannot start below 0 Kg.");
            }

            ProduceId = produceId;
            ProduceName = produceName;
            _availableKg = initialKg;
        }

        public void AddKg(decimal kg)
        {
            if (kg <= 0)
            {
                throw new ArgumentException("Added quantity must be greater than 0.");
            }

            _availableKg += kg;
        }

        public void RemoveKg(decimal kg)
        {
            if (kg <= 0)
            {
                throw new ArgumentException("Quantity must be greater than 0.");
            }

            if (kg > _availableKg)
            {
                throw new InvalidOperationException("Not enough stock available.");
            }

            _availableKg -= kg;
        }
    }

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