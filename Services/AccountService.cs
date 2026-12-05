
using Microsoft.AspNetCore.Identity;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class AccountService
    {
        private readonly IMongoCollection<User> _users;
        private readonly PasswordHasher<User> _passwordHasher;

        public AccountService(
            MongoDbService mongoDb,
            PasswordHasher<User> passwordHasher)
        {
            _users = mongoDb.Database.GetCollection<User>("Users");
            _passwordHasher = passwordHasher;
        }

        // TẠO CHỈ MỤC DUY NHẤT CHO EMAIL
        public async Task EnsureIndexesAsync()
        {
            var indexKeys = Builders<User>.IndexKeys
                .Ascending(x => x.NormalizedEmail);

            var indexOptions = new CreateIndexOptions
            {
                Unique = true
            };

            var index = new CreateIndexModel<User>(
                indexKeys,
                indexOptions
            );

            await _users.Indexes.CreateOneAsync(index);
        }

        // CHUẨN HÓA EMAIL
        private static string NormalizeEmail(string email)
        {
            return (email ?? string.Empty)
                .Trim()
                .ToUpperInvariant();
        }

        // TÌM TÀI KHOẢN THEO EMAIL
        public async Task<User?> GetByEmailAsync(string email)
        {
            var normalizedEmail = NormalizeEmail(email);

            return await _users
                .Find(x => x.NormalizedEmail == normalizedEmail)
                .FirstOrDefaultAsync();
        }

        // KIỂM TRA EMAIL ĐÃ TỒN TẠI
        public async Task<bool> EmailExistsAsync(string email)
        {
            var normalizedEmail = NormalizeEmail(email);

            return await _users
                .Find(x => x.NormalizedEmail == normalizedEmail)
                .AnyAsync();
        }

        // ĐĂNG KÝ TÀI KHOẢN MỚI
        public async Task<bool> RegisterAsync(
            User user,
            string password)
        {
            await EnsureIndexesAsync();

            user.Email = user.Email.Trim();
            user.NormalizedEmail = NormalizeEmail(user.Email);
            user.FullName = user.FullName.Trim();
            user.Phone = user.Phone.Trim();

            user.Role = "Customer";
            user.CreatedAt = DateTime.UtcNow;
            user.MembershipTierKey = "bronze";
            user.MembershipTierAchievedAtUtc = user.CreatedAt;
            user.MembershipCompletedOrderCount = 0;
            user.MembershipTierInitialized = true;

            // Tài khoản mới mặc định được hoạt động
            user.IsLocked = false;
            user.LockedAt = null;
            user.LockReason = string.Empty;

            if (await EmailExistsAsync(user.Email))
            {
                return false;
            }

            user.PasswordHash = _passwordHasher.HashPassword(
                user,
                password
            );

            try
            {
                await _users.InsertOneAsync(user);
                return true;
            }
            catch (MongoWriteException)
            {
                // Email có thể đã được đăng ký đồng thời
                return false;
            }
        }

        // KIỂM TRA MẬT KHẨU ĐĂNG NHẬP
        public async Task<bool> VerifyPasswordAsync(
            User user,
            string password)
        {
            // Không cho phép tài khoản bị khóa đăng nhập
            if (user.IsLocked)
            {
                return false;
            }

            var result = _passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                password
            );

            if (result == PasswordVerificationResult.Failed)
            {
                return false;
            }

            // Tự động nâng cấp mã hóa mật khẩu nếu cần
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                var newPasswordHash = _passwordHasher.HashPassword(
                    user,
                    password
                );

                // Chỉ cập nhật PasswordHash, không ghi đè
                // những dữ liệu khác của tài khoản
                var update = Builders<User>.Update
                    .Set(x => x.PasswordHash, newPasswordHash);

                await _users.UpdateOneAsync(
                    x => x.Id == user.Id,
                    update
                );
            }

            return true;
        }

        // LƯU MÃ KHÔI PHỤC MẬT KHẨU
        public async Task<bool> SavePasswordResetTokenAsync(
            string email,
            string tokenHash,
            DateTime expiry)
        {
            var normalizedEmail = NormalizeEmail(email);

            var update = Builders<User>.Update
                .Set(x => x.PasswordResetTokenHash, tokenHash)
                .Set(x => x.PasswordResetTokenExpiry, expiry);

            var result = await _users.UpdateOneAsync(
                x => x.NormalizedEmail == normalizedEmail,
                update
            );

            return result.MatchedCount > 0;
        }

        // ĐỔI MẬT KHẨU BẰNG MÃ KHÔI PHỤC
        public async Task<bool> ResetPasswordAsync(
            string email,
            string tokenHash,
            string newPassword)
        {
            var normalizedEmail = NormalizeEmail(email);

            var user = await _users
                .Find(x =>
                    x.NormalizedEmail == normalizedEmail &&
                    x.PasswordResetTokenHash == tokenHash &&
                    x.PasswordResetTokenExpiry > DateTime.UtcNow
                )
                .FirstOrDefaultAsync();

            if (user == null)
            {
                return false;
            }

            var newPasswordHash = _passwordHasher.HashPassword(
                user,
                newPassword
            );

            var filter = Builders<User>.Filter.And(
                Builders<User>.Filter.Eq(
                    x => x.Id,
                    user.Id
                ),
                Builders<User>.Filter.Eq(
                    x => x.PasswordResetTokenHash,
                    tokenHash
                ),
                Builders<User>.Filter.Gt(
                    x => x.PasswordResetTokenExpiry,
                    DateTime.UtcNow
                )
            );

            var update = Builders<User>.Update
                .Set(x => x.PasswordHash, newPasswordHash)
                .Unset(x => x.PasswordResetTokenHash)
                .Unset(x => x.PasswordResetTokenExpiry);

            var result = await _users.UpdateOneAsync(
                filter,
                update
            );

            return result.ModifiedCount > 0;
        }

        // TÌM TÀI KHOẢN BẰNG EMAIL HOẶC SỐ ĐIỆN THOẠI
        public async Task<User?> GetByEmailOrPhoneAsync(
            string emailOrPhone)
        {
            if (string.IsNullOrWhiteSpace(emailOrPhone))
            {
                return null;
            }

            var value = emailOrPhone.Trim();
            var normalizedEmail = NormalizeEmail(value);

            return await _users
                .Find(x =>
                    x.NormalizedEmail == normalizedEmail ||
                    x.Phone == value
                )
                .FirstOrDefaultAsync();
        }

        // LẤY THÔNG TIN KHÁCH HÀNG THEO ID
        public async Task<User?> GetByIdAsync(string userId)
        {
            return await _users
                .Find(x => x.Id == userId)
                .FirstOrDefaultAsync();
        }

        public Task<List<User>> GetCustomersAsync()
        {
            return _users
                .Find(user => user.Role == "Customer")
                .SortBy(user => user.FullName)
                .ToListAsync();
        }

        // CẬP NHẬT HỒ SƠ KHÁCH HÀNG
        public async Task<bool> UpdateProfileAsync(
            string userId,
            string fullName,
            string phone,
            string gender,
            DateTime? dateOfBirth)
        {
            var update = Builders<User>.Update
                .Set(x => x.FullName, fullName.Trim())
                .Set(x => x.Phone, phone.Trim())
                .Set(x => x.Gender, gender)
                .Set(x => x.DateOfBirth, dateOfBirth);

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<bool> UpdateAvatarAsync(
            string userId,
            string avatarUrl)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _) ||
                string.IsNullOrWhiteSpace(avatarUrl))
            {
                return false;
            }

            var result = await _users.UpdateOneAsync(
                user => user.Id == userId,
                Builders<User>.Update.Set(user => user.AvatarUrl, avatarUrl));

            return result.MatchedCount > 0;
        }

        public async Task<(bool Success, string Message)> ChangePasswordAsync(
            string userId,
            string currentPassword,
            string newPassword)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return (false, "Tài khoản không hợp lệ.");
            }

            var user = await GetByIdAsync(userId);
            if (user == null)
            {
                return (false, "Không tìm thấy tài khoản.");
            }

            var verification = _passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                currentPassword);

            if (verification == PasswordVerificationResult.Failed)
            {
                return (false, "Mật khẩu hiện tại không chính xác.");
            }

            var newPasswordHash = _passwordHasher.HashPassword(user, newPassword);
            var result = await _users.UpdateOneAsync(
                x => x.Id == userId &&
                     x.PasswordHash == user.PasswordHash,
                Builders<User>.Update.Set(x => x.PasswordHash, newPasswordHash));

            return result.ModifiedCount > 0
                ? (true, "Đổi mật khẩu thành công.")
                : (false, "Thông tin tài khoản vừa thay đổi. Vui lòng tải lại và thử lại.");
        }

        public async Task<List<CustomerAddress>> GetAddressesAsync(string userId)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return new List<CustomerAddress>();
            }

            var user = await GetByIdAsync(userId);
            return user?.Addresses ?? new List<CustomerAddress>();
        }

        public async Task<bool> SaveAddressAsync(
            string userId,
            CustomerAddress address)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return false;
            }

            var user = await GetByIdAsync(userId);
            if (user == null)
            {
                return false;
            }

            user.Addresses ??= new List<CustomerAddress>();
            var existing = string.IsNullOrWhiteSpace(address.Id)
                ? null
                : user.Addresses.FirstOrDefault(x => x.Id == address.Id);
            var wasDefault = existing?.IsDefault == true;

            if (!string.IsNullOrWhiteSpace(address.Id) && existing == null)
            {
                return false;
            }

            if (existing == null)
            {
                address.Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString();
                user.Addresses.Add(address);
            }
            else
            {
                var index = user.Addresses.IndexOf(existing);
                user.Addresses[index] = address;
            }

            var defaultAddressId = address.IsDefault
                ? address.Id
                : wasDefault
                    ? user.Addresses.FirstOrDefault(x => x.Id != address.Id)?.Id
                        ?? address.Id
                    : user.Addresses.FirstOrDefault(x => x.IsDefault)?.Id
                        ?? address.Id;
            foreach (var item in user.Addresses)
                item.IsDefault = item.Id == defaultAddressId;

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<User>.Update.Set(x => x.Addresses, user.Addresses));

            return result.MatchedCount > 0;
        }

        public async Task<bool> SetDefaultAddressAsync(
            string userId,
            string addressId)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _) ||
                !MongoDB.Bson.ObjectId.TryParse(addressId, out _))
            {
                return false;
            }

            var user = await GetByIdAsync(userId);
            if (user?.Addresses == null)
            {
                return false;
            }

            var address = user.Addresses.FirstOrDefault(x => x.Id == addressId);
            if (address == null)
            {
                return false;
            }

            foreach (var item in user.Addresses)
            {
                item.IsDefault = item.Id == addressId;
            }

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<User>.Update.Set(x => x.Addresses, user.Addresses));

            return result.MatchedCount > 0;
        }

        public async Task<bool> DeleteAddressAsync(
            string userId,
            string addressId)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _) ||
                !MongoDB.Bson.ObjectId.TryParse(addressId, out _))
            {
                return false;
            }

            var user = await GetByIdAsync(userId);
            if (user?.Addresses == null)
            {
                return false;
            }

            var address = user.Addresses.FirstOrDefault(x => x.Id == addressId);
            if (address == null)
            {
                return false;
            }

            user.Addresses.Remove(address);
            if (address.IsDefault && user.Addresses.Count > 0)
            {
                user.Addresses[0].IsDefault = true;
            }

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<User>.Update.Set(x => x.Addresses, user.Addresses));

            return result.MatchedCount > 0;
        }

        public async Task<bool> UpdateInvoiceInformationAsync(
            string userId,
            InvoiceInformation invoiceInformation)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return false;
            }

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<User>.Update.Set(
                    x => x.InvoiceInformation,
                    invoiceInformation));

            return result.MatchedCount > 0;
        }

        // KHÓA TÀI KHOẢN KHÁCH HÀNG
        public async Task<bool> LockCustomerAsync(
            string userId,
            string? reason)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return false;
            }

            var update = Builders<User>.Update
                .Set(x => x.IsLocked, true)
                .Set(x => x.LockedAt, DateTime.UtcNow)
                .Set(
                    x => x.LockReason,
                    string.IsNullOrWhiteSpace(reason)
                        ? "Tài khoản bị khóa bởi quản trị viên."
                        : reason.Trim()
                );

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId &&
                     x.Role == "Customer" &&
                     x.IsLocked == false,
                update
            );

            return result.ModifiedCount > 0;
        }

        // MỞ KHÓA TÀI KHOẢN KHÁCH HÀNG
        public async Task<bool> UnlockCustomerAsync(string userId)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            {
                return false;
            }

            var update = Builders<User>.Update
                .Set(x => x.IsLocked, false)
                .Set(x => x.LockedAt, null)
                .Set(x => x.LockReason, string.Empty);

            var result = await _users.UpdateOneAsync(
                x => x.Id == userId &&
                     x.Role == "Customer",
                update
            );

            return result.ModifiedCount > 0;
        }
    }
}
