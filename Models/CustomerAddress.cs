using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    public class CustomerAddress
    {
        [BsonElement("addressId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = ObjectId.GenerateNewId().ToString();

        [BsonElement("recipientName")]
        public string RecipientName { get; set; } = string.Empty;

        [BsonElement("phone")]
        public string Phone { get; set; } = string.Empty;

        [BsonElement("province")]
        public string Province { get; set; } = string.Empty;

        [BsonElement("district")]
        public string District { get; set; } = string.Empty;

        [BsonElement("ward")]
        public string Ward { get; set; } = string.Empty;

        [BsonElement("streetAddress")]
        public string StreetAddress { get; set; } = string.Empty;

        [BsonElement("isDefault")]
        public bool IsDefault { get; set; }
    }
}
