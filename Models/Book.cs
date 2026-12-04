
using System;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Book
    {
        // ID MongoDB
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        // Tên sách
        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        // Tác giả
        [BsonElement("author")]
        public string Author { get; set; } = string.Empty;

        // Danh mục
        [BsonElement("category")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Category { get; set; } = string.Empty;

        // Nhà xuất bản
        [BsonElement("publisher")]
        public string Publisher { get; set; } = string.Empty;

        // Mã ISBN
        [BsonElement("isbn")]
        public string ISBN { get; set; } = string.Empty;

        // Mô tả sách
        [BsonElement("description")]
        public string Description { get; set; } = string.Empty;

        // Đường dẫn ảnh bìa
        [BsonElement("image")]
        public string ImageUrl { get; set; } = string.Empty;

        // Giá bán
        [BsonElement("price")]
        public decimal Price { get; set; }

        // Giá gốc
        [BsonElement("originalPrice")]
        public decimal OriginalPrice { get; set; }

        // Số lượng tồn kho
        [BsonElement("stock")]
        public int Stock { get; set; }

        // Sách nổi bật
        [BsonElement("featured")]
        public bool IsFeatured { get; set; } = false;

        // Số sách đã bán (được giữ nguyên khi chỉnh sửa sách)
        [BsonElement("sold")]
        public int Sold { get; set; }

        // Trạng thái hiển thị hiện có trong collection
        [BsonElement("active")]
        public bool IsActive { get; set; } = true;

        [BsonElement("isNew")]
        public bool IsNew { get; set; }

        [BsonIgnore]
        public string CategoryName { get; set; } = string.Empty;

        // Ngày tạo
        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
