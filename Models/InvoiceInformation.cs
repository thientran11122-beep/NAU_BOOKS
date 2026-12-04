using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    public class InvoiceInformation
    {
        [BsonElement("name")]
        public string Name { get; set; } = string.Empty;

        [BsonElement("taxNumber")]
        public string TaxNumber { get; set; } = string.Empty;

        [BsonElement("address")]
        public string Address { get; set; } = string.Empty;

        [BsonElement("email")]
        public string Email { get; set; } = string.Empty;
    }
}
