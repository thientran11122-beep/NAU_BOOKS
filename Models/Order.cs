using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Order
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [BsonElement("orderCode")]
        public string OrderCode { get; set; } = string.Empty;

        [BsonElement("code")]
        public string LegacyCode
        {
            get => OrderCode;
            set
            {
                if (string.IsNullOrWhiteSpace(OrderCode))
                {
                    OrderCode = value;
                }
            }
        }

        [BsonElement("userId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string UserId { get; set; } = string.Empty;

        [BsonElement("user")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? LegacyUserId
        {
            get => null;
            set
            {
                if (string.IsNullOrWhiteSpace(UserId))
                    UserId = value ?? string.Empty;
            }
        }

        [BsonIgnore]
        public string OwnerId =>
            string.IsNullOrWhiteSpace(UserId) ? LegacyUserId ?? string.Empty : UserId;

        [BsonElement("customerName")]
        public string CustomerName { get; set; } = string.Empty;

        [BsonElement("phone")]
        public string Phone { get; set; } = string.Empty;

        [BsonElement("email")]
        public string Email { get; set; } = string.Empty;

        [BsonElement("address")]
        public string Address { get; set; } = string.Empty;

        [BsonElement("customer")]
        [BsonIgnoreIfNull]
        public LegacyOrderCustomer? LegacyCustomer
        {
            get => null;
            set
            {
                if (value == null)
                    return;

                CustomerName = string.IsNullOrWhiteSpace(CustomerName)
                    ? value.Name
                    : CustomerName;
                Phone = string.IsNullOrWhiteSpace(Phone)
                    ? value.Phone
                    : Phone;
                Email = string.IsNullOrWhiteSpace(Email)
                    ? value.Email
                    : Email;
                Address = string.IsNullOrWhiteSpace(Address)
                    ? value.Address
                    : Address;
            }
        }

        [BsonElement("province")]
        public string Province { get; set; } = string.Empty;

        [BsonElement("ward")]
        public string Ward { get; set; } = string.Empty;

        [BsonElement("note")]
        public string Note { get; set; } = string.Empty;

        [BsonElement("items")]
        public List<OrderItem> Items { get; set; } = new();

        [BsonElement("totalAmount")]
        public decimal TotalAmount { get; set; }

        [BsonElement("subtotalAmount")]
        public decimal SubtotalAmount { get; set; }

        [BsonElement("shippingAmount")]
        public decimal ShippingAmount { get; set; }

        [BsonElement("voucherId")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? VoucherId { get; set; }

        [BsonElement("voucherCode")]
        [BsonIgnoreIfNull]
        public string? VoucherCode { get; set; }

        [BsonElement("voucherName")]
        [BsonIgnoreIfNull]
        public string? VoucherName { get; set; }

        [BsonElement("voucherDiscountAmount")]
        public decimal VoucherDiscountAmount { get; set; }

        [BsonElement("total")]
        [BsonIgnoreIfNull]
        public decimal? LegacyTotal
        {
            get => null;
            set
            {
                if (value.HasValue && TotalAmount == 0)
                    TotalAmount = value.Value;
            }
        }

        [BsonElement("paymentMethod")]
        public string PaymentMethod { get; set; } = "COD";

        [BsonElement("paymentStatus")]
        public string PaymentStatus { get; set; } = "Chưa thanh toán";

        [BsonElement("paymentDetails")]
        [BsonIgnoreIfNull]
        public OrderPaymentDetails? PaymentDetails { get; set; }

        [BsonElement("paymentHistory")]
        public List<PaymentStatusHistoryEntry> PaymentHistory { get; set; } = new();

        [BsonElement("status")]
        public string Status { get; set; } = "Chờ xác nhận";

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [BsonElement("updatedAt")]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        [BsonElement("statusHistory")]
        public List<OrderStatusHistory> StatusHistory { get; set; } = new();
    }

    public class LegacyOrderCustomer
    {
        [BsonElement("name")]
        public string Name { get; set; } = string.Empty;

        [BsonElement("email")]
        public string Email { get; set; } = string.Empty;

        [BsonElement("phone")]
        public string Phone { get; set; } = string.Empty;

        [BsonElement("address")]
        public string Address { get; set; } = string.Empty;
    }
}