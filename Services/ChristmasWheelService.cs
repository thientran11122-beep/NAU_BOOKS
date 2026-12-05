using System.Security.Cryptography;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class ChristmasWheelService
{
    private const int DefaultPageSize = 30;
    private readonly IMongoClient _client;
    private readonly IMongoCollection<ChristmasWheelProgram> _programs;
    private readonly IMongoCollection<ChristmasWheelSpin> _spins;
    private readonly IMongoCollection<ChristmasWheelDailyUsage> _dailyUsage;
    private readonly IMongoCollection<ChristmasWheelPlayerState> _playerStates;
    private readonly IMongoCollection<ChristmasWheelTurnGrant> _turnGrants;
    private readonly IMongoCollection<Voucher> _vouchers;
    private readonly CustomerVoucherService _customerVoucherService;
    private readonly VoucherService _voucherService;
    private readonly ILogger<ChristmasWheelService> _logger;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private volatile bool _indexesEnsured;

    public ChristmasWheelService(
        MongoDbService mongoDbService,
        CustomerVoucherService customerVoucherService,
        VoucherService voucherService,
        ILogger<ChristmasWheelService> logger)
    {
        var database = mongoDbService.Database;
        _client = database.Client;
        _programs = database.GetCollection<ChristmasWheelProgram>(
            "christmas_wheel_programs");
        _spins = database.GetCollection<ChristmasWheelSpin>(
            "christmas_wheel_spins");
        _dailyUsage = database.GetCollection<ChristmasWheelDailyUsage>(
            "christmas_wheel_daily_usage");
        _playerStates = database.GetCollection<ChristmasWheelPlayerState>(
            "christmas_wheel_player_states");
        _turnGrants = database.GetCollection<ChristmasWheelTurnGrant>(
            "christmas_wheel_turn_grants");
        _vouchers = database.GetCollection<Voucher>("vouchers");
        _customerVoucherService = customerVoucherService;
        _voucherService = voucherService;
        _logger = logger;
    }

    public Task<List<ChristmasWheelProgram>> GetAllProgramsAsync() =>
        _programs.Find(_ => true)
            .SortByDescending(program => program.CreatedAtUtc)
            .ToListAsync();

    public async Task<ChristmasWheelProgram?> GetByIdAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return null;

        return await _programs.Find(program => program.Id == id)
            .FirstOrDefaultAsync();
    }

    public async Task<ChristmasWheelProgram?> GetActiveProgramAsync(DateTime? nowUtc = null)
    {
        var now = AsUtc(nowUtc ?? DateTime.UtcNow);
        return await _programs.Find(program =>
                program.IsActive &&
                program.StartsAtUtc <= now &&
                program.EndsAtUtc > now)
            .SortByDescending(program => program.StartsAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<ChristmasWheelProgram?> GetDisplayProgramAsync(DateTime? nowUtc = null)
    {
        var now = AsUtc(nowUtc ?? DateTime.UtcNow);
        var active = await GetActiveProgramAsync(now);
        if (active != null)
            return active;

        var upcoming = await _programs.Find(program =>
                program.IsActive &&
                program.StartsAtUtc > now)
            .SortBy(program => program.StartsAtUtc)
            .FirstOrDefaultAsync();
        if (upcoming != null)
            return upcoming;

        return await _programs.Find(_ => true)
            .SortByDescending(program => program.UpdatedAtUtc)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> HasOverlappingActiveProgramAsync(
        string? excludedId,
        DateTime startsAtUtc,
        DateTime endsAtUtc)
    {
        var filter = Builders<ChristmasWheelProgram>.Filter.And(
            Builders<ChristmasWheelProgram>.Filter.Eq(program => program.IsActive, true),
            Builders<ChristmasWheelProgram>.Filter.Lt(program => program.StartsAtUtc, endsAtUtc),
            Builders<ChristmasWheelProgram>.Filter.Gt(program => program.EndsAtUtc, startsAtUtc));
        if (ObjectId.TryParse(excludedId, out _))
            filter &= Builders<ChristmasWheelProgram>.Filter.Ne(program => program.Id, excludedId);

        return await _programs.Find(filter).AnyAsync();
    }

    public async Task CreateProgramAsync(ChristmasWheelProgram program)
    {
        program.Id = ObjectId.GenerateNewId().ToString();
        program.CreatedAtUtc = DateTime.UtcNow;
        program.UpdatedAtUtc = program.CreatedAtUtc;
        program.Prizes ??= new List<ChristmasWheelPrize>();
        foreach (var prize in program.Prizes)
        {
            if (string.IsNullOrWhiteSpace(prize.Id))
                prize.Id = Guid.NewGuid().ToString("N");
            prize.RemainingQuantity = prize.InitialQuantity;
        }
        await _programs.InsertOneAsync(program);
    }

    public async Task<bool> UpdateProgramAsync(
        string id,
        ChristmasWheelProgram updated,
        long expectedUpdatedAtTicks)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var existing = await GetByIdAsync(id);
        if (existing == null || existing.UpdatedAtUtc.Ticks != expectedUpdatedAtTicks)
            return false;

        updated.Prizes = MergePrizeInventory(existing.Prizes, updated.Prizes);
        updated.UpdatedAtUtc = DateTime.UtcNow;
        var update = Builders<ChristmasWheelProgram>.Update
            .Set(program => program.Name, updated.Name)
            .Set(program => program.Description, updated.Description)
            .Set(program => program.StartsAtUtc, updated.StartsAtUtc)
            .Set(program => program.EndsAtUtc, updated.EndsAtUtc)
            .Set(program => program.IsActive, updated.IsActive)
            .Set(program => program.DailySpinsPerUser, updated.DailySpinsPerUser)
            .Set(program => program.MaximumSpinsPerUser, updated.MaximumSpinsPerUser)
            .Set(program => program.RequireLogin, updated.RequireLogin)
            .Set(program => program.ShowRemainingPrizes, updated.ShowRemainingPrizes)
            .Set(program => program.Prizes, updated.Prizes)
            .Set(program => program.UpdatedAtUtc, updated.UpdatedAtUtc);

        var result = await _programs.UpdateOneAsync(
            program => program.Id == id &&
                       program.UpdatedAtUtc == existing.UpdatedAtUtc,
            update);
        return result.ModifiedCount > 0;
    }

    public async Task<bool> ToggleProgramAsync(string id)
    {
        var existing = await GetByIdAsync(id);
        if (existing == null)
            return false;

        if (!existing.IsActive &&
            await HasOverlappingActiveProgramAsync(
                id,
                existing.StartsAtUtc,
                existing.EndsAtUtc))
        {
            return false;
        }

        if (!existing.IsActive &&
            (existing.Prizes.Where(prize => prize.IsActive)
                 .Sum(prize => prize.ProbabilityBasisPoints) != 10000 ||
             !existing.Prizes.Any(prize =>
                 prize.IsActive &&
                 prize.ProbabilityBasisPoints > 0 &&
                 (prize.RemainingQuantity == null ||
                  prize.RemainingQuantity > 0))))
        {
            return false;
        }

        var result = await _programs.UpdateOneAsync(
            program => program.Id == id &&
                       program.IsActive == existing.IsActive &&
                       program.UpdatedAtUtc == existing.UpdatedAtUtc,
            Builders<ChristmasWheelProgram>.Update
                .Set(program => program.IsActive, !existing.IsActive)
                .Set(program => program.UpdatedAtUtc, DateTime.UtcNow));
        return result.ModifiedCount > 0;
    }

    public async Task<(int RemainingTurns, int BonusTurns)> GetPlayerStatusAsync(
        ChristmasWheelProgram program,
        string playerKey,
        string dayKey)
    {
        if (!ObjectId.TryParse(program.Id, out _))
            return (0, 0);

        var stateId = CreatePlayerStateId(program.Id!, playerKey);
        var dailyId = CreateDailyUsageId(program.Id!, playerKey, dayKey);
        var state = await _playerStates.Find(item => item.Id == stateId)
            .FirstOrDefaultAsync();
        var daily = await _dailyUsage.Find(item => item.Id == dailyId)
            .FirstOrDefaultAsync();

        return GetRemainingTurns(
            program,
            state?.TotalSpinsUsed ?? 0,
            state?.BonusTurns ?? 0,
            daily?.UsedCount ?? 0);
    }

    public Task<List<ChristmasWheelSpin>> GetHistoryAsync(
        string programId,
        string playerKey,
        int limit = 20) =>
        _spins.Find(spin =>
                spin.ProgramId == programId &&
                spin.PlayerKey == playerKey)
            .SortByDescending(spin => spin.SpunAtUtc)
            .Limit(Math.Clamp(limit, 1, 50))
            .ToListAsync();

    public async Task<ChristmasWheelSpinResult> SpinAsync(
        ChristmasWheelProgram expectedProgram,
        string playerKey,
        string? userId,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(expectedProgram.Id, out _) ||
            string.IsNullOrWhiteSpace(playerKey) ||
            requestId.Length != 32 ||
            !requestId.All(Uri.IsHexDigit))
        {
            return Failure("invalid_request", "Yêu cầu quay không hợp lệ.");
        }

        await EnsureIndexesAsync();
        await _voucherService.EnsureIndexesAsync();
        if (userId != null)
            await _customerVoucherService.EnsureVoucherIndexAsync();

        var existing = await FindRequestAsync(playerKey, requestId);
        if (existing != null)
            return await BuildExistingSpinResultAsync(existing);

        try
        {
            using var session = await _client.StartSessionAsync(
                cancellationToken: cancellationToken);
            return await session.WithTransactionAsync(
                async (transaction, token) =>
                {
                    var duplicate = await _spins
                        .Find(transaction, spin =>
                            spin.PlayerKey == playerKey &&
                            spin.RequestId == requestId)
                        .FirstOrDefaultAsync(token);
                    if (duplicate != null)
                        return await BuildExistingSpinResultAsync(duplicate);

                    var now = DateTime.UtcNow;
                    var program = await _programs
                        .Find(transaction, item =>
                            item.Id == expectedProgram.Id &&
                            item.IsActive &&
                            item.StartsAtUtc <= now &&
                            item.EndsAtUtc > now)
                        .FirstOrDefaultAsync(token);
                    if (program == null)
                        return Failure("not_active", "Chương trình hiện không hoạt động.");

                    if (program.RequireLogin && userId == null)
                        return Failure("login_required", "Vui lòng đăng nhập để tham gia.");
                    if (userId == null && program.Prizes.Any(prize =>
                            prize.IsActive &&
                            prize.ProbabilityBasisPoints > 0 &&
                            (prize.RemainingQuantity == null ||
                             prize.RemainingQuantity > 0) &&
                            prize.RewardType is
                                ChristmasWheelRewardTypes.VoucherPercentage or
                                ChristmasWheelRewardTypes.VoucherAmount))
                    {
                        return Failure(
                            "login_required",
                            "Vui lòng đăng nhập để nhận voucher gắn với tài khoản.");
                    }

                    var availablePrizes = program.Prizes
                        .Where(prize =>
                            prize.IsActive &&
                            prize.ProbabilityBasisPoints > 0 &&
                            (prize.RemainingQuantity == null ||
                             prize.RemainingQuantity > 0))
                        .ToList();
                    var voucherTemplateIds = availablePrizes
                        .Where(prize =>
                            (prize.RewardType is
                                ChristmasWheelRewardTypes.VoucherPercentage or
                                ChristmasWheelRewardTypes.VoucherAmount) &&
                            ObjectId.TryParse(prize.VoucherTemplateId, out _))
                        .Select(prize => prize.VoucherTemplateId!)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                    var usableTemplateIds = new HashSet<string>(StringComparer.Ordinal);
                    if (voucherTemplateIds.Count > 0)
                    {
                        var usableVoucherTemplates = await _vouchers
                            .Find(transaction, voucher =>
                                voucherTemplateIds.Contains(voucher.Id!) &&
                                voucher.IsActive &&
                                voucher.StartsAtUtc <= now &&
                                voucher.EndsAtUtc > now &&
                                (!voucher.UsageLimit.HasValue ||
                                 voucher.UsedCount < voucher.UsageLimit))
                            .Project(voucher => voucher.Id)
                            .ToListAsync(token);
                        usableTemplateIds = usableVoucherTemplates
                            .Where(id => id != null)
                            .Select(id => id!)
                            .ToHashSet(StringComparer.Ordinal);
                    }
                    availablePrizes = availablePrizes
                        .Where(prize =>
                            prize.RewardType is not (
                                ChristmasWheelRewardTypes.VoucherPercentage or
                                ChristmasWheelRewardTypes.VoucherAmount) ||
                            string.IsNullOrWhiteSpace(prize.VoucherTemplateId) ||
                            usableTemplateIds.Contains(prize.VoucherTemplateId))
                        .ToList();
                    if (availablePrizes.Count == 0)
                        return Failure("no_prizes", "Hiện không còn phần thưởng khả dụng.");

                    var dayKey = GetVietnamDayKey(now);
                    var playerStateId = CreatePlayerStateId(program.Id!, playerKey);
                    var dailyUsageId = CreateDailyUsageId(
                        program.Id!,
                        playerKey,
                        dayKey);
                    var state = await _playerStates
                        .Find(transaction, item => item.Id == playerStateId)
                        .FirstOrDefaultAsync(token);
                    var daily = await _dailyUsage
                        .Find(transaction, item => item.Id == dailyUsageId)
                        .FirstOrDefaultAsync(token);
                    var totalUsed = state?.TotalSpinsUsed ?? 0;
                    var bonusTurns = state?.BonusTurns ?? 0;
                    var dailyUsed = daily?.UsedCount ?? 0;

                    if (program.MaximumSpinsPerUser > 0 &&
                        totalUsed >= program.MaximumSpinsPerUser)
                    {
                        return Failure("maximum_reached", "Bạn đã dùng hết lượt quay của chương trình.");
                    }

                    var useDailyTurn = dailyUsed < program.DailySpinsPerUser;
                    if (!useDailyTurn && bonusTurns <= 0)
                    {
                        return new ChristmasWheelSpinResult
                        {
                            Success = false,
                            Code = "no_turns",
                            Message = "Bạn đã dùng hết lượt quay hôm nay.",
                            RemainingTurns = 0
                        };
                    }

                    var selectedPrize = SelectPrize(availablePrizes);
                    var programFilter = Builders<ChristmasWheelProgram>.Filter.And(
                        Builders<ChristmasWheelProgram>.Filter.Eq(
                            item => item.Id,
                            program.Id),
                        Builders<ChristmasWheelProgram>.Filter.Eq(
                            item => item.UpdatedAtUtc,
                            program.UpdatedAtUtc),
                        Builders<ChristmasWheelProgram>.Filter.Eq(
                            item => item.IsActive,
                            true),
                        Builders<ChristmasWheelProgram>.Filter.Lte(
                            item => item.StartsAtUtc,
                            now),
                        Builders<ChristmasWheelProgram>.Filter.Gt(
                            item => item.EndsAtUtc,
                            now));
                    var programUpdate = Builders<ChristmasWheelProgram>.Update
                        .Inc(item => item.SpinSequence, 1)
                        .Set(item => item.UpdatedAtUtc, now);
                    UpdateOptions? programUpdateOptions = null;
                    if (selectedPrize.RemainingQuantity.HasValue)
                    {
                        programFilter &= Builders<ChristmasWheelProgram>.Filter.ElemMatch(
                                item => item.Prizes,
                                prize =>
                                    prize.Id == selectedPrize.Id &&
                                    prize.IsActive &&
                                    prize.RemainingQuantity > 0);
                        programUpdate = programUpdate.Inc(
                            "prizes.$[prize].remainingQuantity",
                            -1);
                        programUpdateOptions = new UpdateOptions
                        {
                            ArrayFilters = new List<ArrayFilterDefinition>
                            {
                                new BsonDocumentArrayFilterDefinition<BsonDocument>(
                                    new BsonDocument
                                    {
                                        { "prize.id", selectedPrize.Id },
                                        { "prize.isActive", true },
                                        { "prize.remainingQuantity", new BsonDocument("$gt", 0) }
                                    })
                            }
                        };
                    }
                    var reservedProgram = await _programs.UpdateOneAsync(
                        transaction,
                        programFilter,
                        programUpdate,
                        programUpdateOptions,
                        token);
                    if (reservedProgram.ModifiedCount != 1)
                        throw new WheelConcurrencyException();

                    if (useDailyTurn)
                    {
                        if (daily == null)
                        {
                            await _dailyUsage.InsertOneAsync(
                                transaction,
                                new ChristmasWheelDailyUsage
                                {
                                    Id = dailyUsageId,
                                    ProgramId = program.Id!,
                                    PlayerKey = playerKey,
                                    DayKey = dayKey,
                                    UsedCount = 1
                                },
                                cancellationToken: token);
                        }
                        else
                        {
                            var dailyUpdate = await _dailyUsage.UpdateOneAsync(
                                transaction,
                                item => item.Id == dailyUsageId &&
                                        item.UsedCount == dailyUsed &&
                                        item.UsedCount < program.DailySpinsPerUser,
                                Builders<ChristmasWheelDailyUsage>.Update
                                    .Inc(item => item.UsedCount, 1),
                                cancellationToken: token);
                            if (dailyUpdate.ModifiedCount != 1)
                                throw new WheelConcurrencyException();
                        }
                    }

                    if (state == null)
                    {
                        await _playerStates.InsertOneAsync(
                            transaction,
                            new ChristmasWheelPlayerState
                            {
                                Id = playerStateId,
                                ProgramId = program.Id!,
                                PlayerKey = playerKey,
                                TotalSpinsUsed = 1,
                                BonusTurns = 0,
                                UpdatedAtUtc = now
                            },
                            cancellationToken: token);
                    }
                    else
                    {
                        var stateFilter = Builders<ChristmasWheelPlayerState>.Filter.And(
                            Builders<ChristmasWheelPlayerState>.Filter.Eq(
                                item => item.Id,
                                playerStateId),
                            Builders<ChristmasWheelPlayerState>.Filter.Eq(
                                item => item.TotalSpinsUsed,
                                totalUsed));
                        var stateUpdate = Builders<ChristmasWheelPlayerState>.Update
                            .Inc(item => item.TotalSpinsUsed, 1)
                            .Set(item => item.UpdatedAtUtc, now);
                        if (!useDailyTurn)
                        {
                            stateFilter &= Builders<ChristmasWheelPlayerState>.Filter.Gt(
                                item => item.BonusTurns,
                                0);
                            stateUpdate = stateUpdate.Inc(
                                item => item.BonusTurns,
                                -1);
                        }

                        var stateResult = await _playerStates.UpdateOneAsync(
                            transaction,
                            stateFilter,
                            stateUpdate,
                            cancellationToken: token);
                        if (stateResult.ModifiedCount != 1)
                            throw new WheelConcurrencyException();
                    }

                    var resultVoucher = selectedPrize.RewardType is
                        ChristmasWheelRewardTypes.VoucherPercentage or
                        ChristmasWheelRewardTypes.VoucherAmount
                            ? await CreateRewardVoucherAsync(
                                transaction,
                                program,
                                selectedPrize,
                                userId,
                                now,
                                token)
                            : null;

                    var isNoPrize = selectedPrize.RewardType ==
                                    ChristmasWheelRewardTypes.NoPrize;
                    var spin = new ChristmasWheelSpin
                    {
                        Id = ObjectId.GenerateNewId().ToString(),
                        ProgramId = program.Id!,
                        PlayerKey = playerKey,
                        UserId = userId,
                        RequestId = requestId.ToUpperInvariant(),
                        DayKey = dayKey,
                        PrizeId = selectedPrize.Id,
                        PrizeName = selectedPrize.Name,
                        PrizeDescription = selectedPrize.Description,
                        Segments = availablePrizes.Select(ToSegment).ToList(),
                        RewardType = selectedPrize.RewardType,
                        VoucherId = resultVoucher?.Id,
                        VoucherCode = resultVoucher?.Code,
                        Status = isNoPrize
                            ? "NoPrize"
                            : resultVoucher != null
                                ? "VoucherIssued"
                                : "PendingDelivery",
                        SpunAtUtc = now
                    };
                    await _spins.InsertOneAsync(
                        transaction,
                        spin,
                        cancellationToken: token);

                    var newDailyUsed = dailyUsed + (useDailyTurn ? 1 : 0);
                    var newTotalUsed = totalUsed + 1;
                    var newBonusTurns = bonusTurns - (useDailyTurn ? 0 : 1);
                    var remainingTurns = GetRemainingTurns(
                        program,
                        newTotalUsed,
                        newBonusTurns,
                        newDailyUsed).RemainingTurns;

                    return new ChristmasWheelSpinResult
                    {
                        Success = true,
                        Code = isNoPrize ? "no_prize" : "won",
                        Message = isNoPrize
                            ? "Chúc bạn may mắn lần sau!"
                            : "Chúc mừng bạn đã trúng thưởng!",
                        SpinId = spin.Id,
                        PrizeId = spin.PrizeId,
                        PrizeName = spin.PrizeName,
                        PrizeDescription = spin.PrizeDescription,
                        RewardType = spin.RewardType,
                        VoucherCode = spin.VoucherCode,
                        RemainingTurns = remainingTurns,
                        Segments = availablePrizes.Select(ToSegment).ToList()
                    };
                },
                new TransactionOptions(
                    readConcern: ReadConcern.Snapshot,
                    readPreference: ReadPreference.Primary,
                    writeConcern: WriteConcern.WMajority),
                cancellationToken);
        }
        catch (WheelConcurrencyException)
        {
            return Failure(
                "try_again",
                "Lượt quay vừa được cập nhật ở nơi khác. Vui lòng thử lại.");
        }
        catch (MongoWriteException ex)
            when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            var duplicate = await FindRequestAsync(playerKey, requestId);
            if (duplicate != null)
                return await BuildExistingSpinResultAsync(duplicate);

            _logger.LogError(ex, "Lỗi trùng khóa khi ghi kết quả vòng quay.");
            return Failure("temporarily_unavailable", "Chưa thể quay lúc này. Vui lòng thử lại sau.");
        }
    }

    public async Task<(List<ChristmasWheelSpin> Spins, long TotalCount)> GetSpinsAsync(
        string? programId,
        string? status,
        int page)
    {
        var filters = new List<FilterDefinition<ChristmasWheelSpin>>();
        if (ObjectId.TryParse(programId, out _))
            filters.Add(Builders<ChristmasWheelSpin>.Filter.Eq(spin => spin.ProgramId, programId));
        if (!string.IsNullOrWhiteSpace(status))
            filters.Add(Builders<ChristmasWheelSpin>.Filter.Eq(spin => spin.Status, status));

        var filter = filters.Count == 0
            ? Builders<ChristmasWheelSpin>.Filter.Empty
            : Builders<ChristmasWheelSpin>.Filter.And(filters);
        var totalCount = await _spins.CountDocumentsAsync(filter);
        var totalPages = Math.Max(1, (int)Math.Min(
            Math.Ceiling(totalCount / (double)DefaultPageSize),
            int.MaxValue));
        var selectedPage = Math.Clamp(page, 1, totalPages);
        var skip = (int)Math.Min(
            (long)(selectedPage - 1) * DefaultPageSize,
            int.MaxValue);
        var spins = await _spins.Find(filter)
            .SortByDescending(spin => spin.SpunAtUtc)
            .Skip(skip)
            .Limit(DefaultPageSize)
            .ToListAsync();
        return (spins, totalCount);
    }

    public async Task<bool> FulfillPrizeAsync(
        string spinId,
        string adminUserId,
        string? notes)
    {
        if (!ObjectId.TryParse(spinId, out _) ||
            !ObjectId.TryParse(adminUserId, out _))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var result = await _spins.UpdateOneAsync(
            spin => spin.Id == spinId &&
                    spin.RewardType == ChristmasWheelRewardTypes.Physical &&
                    spin.Status == "PendingDelivery",
            Builders<ChristmasWheelSpin>.Update
                .Set(spin => spin.Status, "Fulfilled")
                .Set(spin => spin.FulfilledAtUtc, now)
                .Set(spin => spin.FulfilledByUserId, adminUserId)
                .Set(spin => spin.FulfillmentNotes,
                    string.IsNullOrWhiteSpace(notes)
                        ? string.Empty
                        : notes.Trim()));
        return result.ModifiedCount > 0;
    }

    public async Task<bool> GrantTurnsAsync(
        string programId,
        string userId,
        string adminUserId,
        int turns,
        string requestId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(programId, out _) ||
            !ObjectId.TryParse(userId, out _) ||
            !ObjectId.TryParse(adminUserId, out _) ||
            turns is < 1 or > 1000 ||
            requestId.Length != 32 ||
            !requestId.All(Uri.IsHexDigit))
        {
            return false;
        }

        await EnsureIndexesAsync();
        var playerKey = CreateUserPlayerKey(userId);
        var grantId = $"{programId}:{requestId.ToUpperInvariant()}";
        using var session = await _client.StartSessionAsync(
            cancellationToken: cancellationToken);
        try
        {
            return await session.WithTransactionAsync(
                async (transaction, token) =>
                {
                    if (await _turnGrants.Find(transaction, grant => grant.Id == grantId)
                            .AnyAsync(token))
                    {
                        return true;
                    }

                    var stateId = CreatePlayerStateId(programId, playerKey);
                    var update = Builders<ChristmasWheelPlayerState>.Update
                        .SetOnInsert(state => state.Id, stateId)
                        .SetOnInsert(state => state.ProgramId, programId)
                        .SetOnInsert(state => state.PlayerKey, playerKey)
                        .SetOnInsert(state => state.TotalSpinsUsed, 0)
                        .Inc(state => state.BonusTurns, turns)
                        .Set(state => state.UpdatedAtUtc, DateTime.UtcNow);
                    await _playerStates.UpdateOneAsync(
                        transaction,
                        state => state.Id == stateId,
                        update,
                        new UpdateOptions { IsUpsert = true },
                        token);

                    await _turnGrants.InsertOneAsync(
                        transaction,
                        new ChristmasWheelTurnGrant
                        {
                            Id = grantId,
                            ProgramId = programId,
                            PlayerKey = playerKey,
                            UserId = userId,
                            Turns = turns,
                            GrantedByUserId = adminUserId,
                            Reason = reason?.Trim() ?? string.Empty,
                            CreatedAtUtc = DateTime.UtcNow
                        },
                        cancellationToken: token);
                    return true;
                },
                new TransactionOptions(writeConcern: WriteConcern.WMajority),
                cancellationToken);
        }
        catch (MongoWriteException ex)
            when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return await _turnGrants.Find(grant => grant.Id == grantId).AnyAsync();
        }
    }

    public static string CreateUserPlayerKey(string userId) => $"user:{userId}";

    public static string GetVietnamDayKey(DateTime nowUtc) =>
        AsUtc(nowUtc).AddHours(7).ToString("yyyy-MM-dd");

    public static string CreateGuestPlayerKey(string token)
    {
        var hash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));
        return $"guest:{Convert.ToHexString(hash)}";
    }

    private async Task EnsureIndexesAsync()
    {
        if (_indexesEnsured)
            return;

        await _indexLock.WaitAsync();
        try
        {
            if (_indexesEnsured)
                return;

            await _spins.Indexes.CreateOneAsync(
                new CreateIndexModel<ChristmasWheelSpin>(
                    Builders<ChristmasWheelSpin>.IndexKeys
                        .Ascending(spin => spin.PlayerKey)
                        .Ascending(spin => spin.RequestId),
                    new CreateIndexOptions { Unique = true }));
            await _spins.Indexes.CreateOneAsync(
                new CreateIndexModel<ChristmasWheelSpin>(
                    Builders<ChristmasWheelSpin>.IndexKeys
                        .Ascending(spin => spin.ProgramId)
                        .Descending(spin => spin.SpunAtUtc)));
            await _spins.Indexes.CreateOneAsync(
                new CreateIndexModel<ChristmasWheelSpin>(
                    Builders<ChristmasWheelSpin>.IndexKeys
                        .Ascending(spin => spin.ProgramId)
                        .Ascending(spin => spin.Status)));
            _indexesEnsured = true;
        }
        finally
        {
            _indexLock.Release();
        }
    }

    private async Task<Voucher> CreateRewardVoucherAsync(
        IClientSessionHandle session,
        ChristmasWheelProgram program,
        ChristmasWheelPrize prize,
        string? userId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(userId, out _) ||
            (string.IsNullOrWhiteSpace(prize.VoucherTemplateId) &&
             prize.VoucherDiscountValue is not > 0) ||
            (!string.IsNullOrWhiteSpace(prize.VoucherTemplateId) &&
             !ObjectId.TryParse(prize.VoucherTemplateId, out _)))
        {
            throw new InvalidOperationException(
                "Voucher prizes require an authenticated account and a valid discount.");
        }

        Voucher? template = null;
        if (ObjectId.TryParse(prize.VoucherTemplateId, out _))
        {
            template = await _vouchers
                .Find(session, voucher =>
                    voucher.Id == prize.VoucherTemplateId &&
                    voucher.IsActive &&
                    voucher.StartsAtUtc <= now &&
                    voucher.EndsAtUtc > now &&
                    (!voucher.UsageLimit.HasValue ||
                     voucher.UsedCount < voucher.UsageLimit))
                .FirstOrDefaultAsync(cancellationToken);
            if (template == null ||
                !IsVoucherTypeCompatible(prize.RewardType, template.DiscountType) ||
                template.DiscountValue <= 0 ||
                (prize.RewardType == ChristmasWheelRewardTypes.VoucherPercentage &&
                 template.DiscountValue > 100))
            {
                throw new InvalidOperationException(
                    "The selected voucher is no longer available for this prize.");
            }
        }

        var isPercentage = template != null
            ? template.DiscountType is "Percentage" or "Percent"
            : prize.RewardType == ChristmasWheelRewardTypes.VoucherPercentage;
        var code = $"XMAS{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
        var voucher = new Voucher
        {
            Id = ObjectId.GenerateNewId().ToString(),
            Code = code,
            NormalizedCode = code,
            Name = prize.Name,
            Description = string.IsNullOrWhiteSpace(prize.Description)
                ? $"Phần thưởng từ chương trình {program.Name}."
                : prize.Description,
            DiscountType = isPercentage ? "Percentage" : "FixedAmount",
            DiscountValue = template?.DiscountValue ?? prize.VoucherDiscountValue!.Value,
            MinimumOrderAmount = template?.MinimumOrderAmount ?? prize.MinimumOrderAmount,
            MaximumDiscountAmount = template?.MaximumDiscountAmount ?? prize.MaximumDiscountAmount,
            StartsAtUtc = now,
            EndsAtUtc = template == null
                ? now.AddDays(prize.VoucherValidityDays)
                : (template.EndsAtUtc < now.AddDays(prize.VoucherValidityDays)
                    ? template.EndsAtUtc
                    : now.AddDays(prize.VoucherValidityDays)),
            UsageLimit = 1,
            UsedCount = 0,
            PerUserLimit = 1,
            IsActive = true,
            IsPublic = false,
            DisplayGroup = "CustomerExclusive",
            ApplicableCategories = template?.ApplicableCategories ?? new List<string>(),
            ApplicableBookIds = template?.ApplicableBookIds ?? new List<string>(),
            ExcludedBookIds = template?.ExcludedBookIds ?? new List<string>(),
            ApplicableUserIds = new List<string> { userId! },
            BannerImage = template?.BannerImage,
            CreatedAt = now,
            UpdatedAt = now
        };
        await _vouchers.InsertOneAsync(
            session,
            voucher,
            cancellationToken: cancellationToken);

        var savedToWallet = await _customerVoucherService.SaveAsync(
            session,
            userId!,
            voucher);
        if (!savedToWallet)
            throw new InvalidOperationException("The generated voucher could not be linked to the account.");

        return voucher;
    }

    private static bool IsVoucherTypeCompatible(
        string rewardType,
        string discountType) =>
        rewardType == ChristmasWheelRewardTypes.VoucherPercentage
            ? discountType is "Percentage" or "Percent"
            : rewardType == ChristmasWheelRewardTypes.VoucherAmount &&
              discountType is "FixedAmount" or "Amount";

    private async Task<ChristmasWheelSpin?> FindRequestAsync(
        string playerKey,
        string requestId) =>
        await _spins.Find(spin =>
                spin.PlayerKey == playerKey &&
                spin.RequestId == requestId.ToUpperInvariant())
            .FirstOrDefaultAsync();

    private async Task<ChristmasWheelSpinResult> BuildExistingSpinResultAsync(
        ChristmasWheelSpin spin)
    {
        var program = await GetByIdAsync(spin.ProgramId);
        var remaining = 0;
        if (program != null)
        {
            remaining = (await GetPlayerStatusAsync(
                program,
                spin.PlayerKey,
                GetVietnamDayKey(DateTime.UtcNow))).RemainingTurns;
        }

        return new ChristmasWheelSpinResult
        {
            Success = true,
            Code = spin.Status == "NoPrize" ? "no_prize" : "won",
            Message = spin.Status == "NoPrize"
                ? "Chúc bạn may mắn lần sau!"
                : "Kết quả quay đã được ghi nhận.",
            SpinId = spin.Id,
            PrizeId = spin.PrizeId,
            PrizeName = spin.PrizeName,
            PrizeDescription = spin.PrizeDescription,
            RewardType = spin.RewardType,
            VoucherCode = spin.VoucherCode,
            RemainingTurns = remaining,
            IsDuplicateRequest = true,
            Segments = spin.Segments
        };
    }

    private static ChristmasWheelPrize SelectPrize(
        IReadOnlyList<ChristmasWheelPrize> prizes)
    {
        var totalWeight = prizes.Sum(prize => prize.ProbabilityBasisPoints);
        if (totalWeight <= 0)
            throw new InvalidOperationException("No positive prize weight is configured.");

        var roll = RandomNumberGenerator.GetInt32(totalWeight);
        foreach (var prize in prizes)
        {
            roll -= prize.ProbabilityBasisPoints;
            if (roll < 0)
                return prize;
        }

        throw new InvalidOperationException("The prize roll did not resolve to a configured prize.");
    }

    private static (int RemainingTurns, int BonusTurns) GetRemainingTurns(
        ChristmasWheelProgram program,
        int totalUsed,
        int bonusTurns,
        int dailyUsed)
    {
        var available = Math.Max(0, program.DailySpinsPerUser - dailyUsed) +
                        Math.Max(0, bonusTurns);
        if (program.MaximumSpinsPerUser > 0)
        {
            available = Math.Min(
                available,
                Math.Max(0, program.MaximumSpinsPerUser - totalUsed));
        }

        return (available, Math.Max(0, bonusTurns));
    }

    private static List<ChristmasWheelPrize> MergePrizeInventory(
        IReadOnlyList<ChristmasWheelPrize> current,
        IReadOnlyList<ChristmasWheelPrize> updated)
    {
        var currentById = current.ToDictionary(prize => prize.Id, StringComparer.Ordinal);
        return updated.Select(prize =>
        {
            if (string.IsNullOrWhiteSpace(prize.Id) ||
                !currentById.TryGetValue(prize.Id, out var existing))
            {
                prize.Id = Guid.NewGuid().ToString("N");
                prize.RemainingQuantity = prize.InitialQuantity;
                return prize;
            }

            if (!existing.InitialQuantity.HasValue ||
                !existing.RemainingQuantity.HasValue)
            {
                prize.RemainingQuantity = prize.InitialQuantity;
                return prize;
            }

            var alreadyAwarded = existing.InitialQuantity.Value -
                                 existing.RemainingQuantity.Value;
            if (prize.InitialQuantity.HasValue &&
                prize.InitialQuantity.Value < alreadyAwarded)
            {
                throw new InvalidOperationException(
                    $"The initial quantity for '{prize.Name}' cannot be lower than the quantity already awarded.");
            }

            prize.RemainingQuantity = prize.InitialQuantity.HasValue
                ? prize.InitialQuantity.Value - alreadyAwarded
                : null;
            return prize;
        }).ToList();
    }

    private static string CreatePlayerStateId(string programId, string playerKey) =>
        $"{programId}:{playerKey}";

    private static string CreateDailyUsageId(
        string programId,
        string playerKey,
        string dayKey) =>
        $"{programId}:{playerKey}:{dayKey}";

    private static ChristmasWheelSegmentViewModel ToSegment(
        ChristmasWheelPrize prize) =>
        new()
        {
            Id = prize.Id,
            Name = prize.Name,
            Icon = prize.Icon,
            ImageUrl = prize.ImageUrl,
            Weight = prize.ProbabilityBasisPoints
        };

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static ChristmasWheelSpinResult Failure(string code, string message) =>
        new()
        {
            Success = false,
            Code = code,
            Message = message
        };

    private sealed class WheelConcurrencyException : Exception
    {
    }
}
