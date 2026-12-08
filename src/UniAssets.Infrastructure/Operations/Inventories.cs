using UniAssets.Application.Caching;
using UniAssets.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using UniAssets.Application;
using UniAssets.Application.Authorization;
using UniAssets.Application.Operations;
using UniAssets.Domain.Authorization;
using UniAssets.Domain.Operations;

namespace UniAssets.Infrastructure.Operations;
public sealed class InventoryOperations(UniAssetsDbContext db, IReadCache cache) : OperationModule(db, cache), IInventoryOperations
{
    public async Task<object[]> InventoryPeople(CurrentAccess actor, CancellationToken ct)
    {
        RequireEquipment(actor);
        return await db.Users.AsNoTracking().Where(u => u.IsActive && db.RoleGrants.Any(g => g.UserId == u.Id &&
            (g.RoleCode == "inventory" || g.RoleCode == "equipment_officer" || g.RoleCode == "manager" || g.RoleCode == "admin")))
            .OrderBy(u => u.FullName).Select(u => (object)new { u.Id, u.FullName, u.Email }).ToArrayAsync(ct);
    }
    public Task<PageResult<InventoryRow>> Inventories(CurrentAccess a, int page, int size, CancellationToken ct)
    {
        var scope = Scope(a, "inventories.read");
        return Page(db.Inventories.AsNoTracking().Where(x => scope.AllUnits || scope.UnitIds.Contains(x.UnitId) || x.UnitIds.Any(unit => scope.UnitIds.Contains(unit)) || x.AssignedUserIds.Contains(a.UserId))
            .OrderByDescending(x => x.CreatedAt).Select(x => new InventoryRow(x.Id, x.Version, x.CreatedAt, x.UpdatedAt, x.UnitIds,
                x.Name, x.RoomId, x.UnitId, x.Status, x.CreatorId, x.FinalizedBy, x.FinalizedAt,
                db.Rooms.Where(room => room.Id == x.RoomId).Select(room => room.Code + " · " + room.Name).FirstOrDefault(),
                x.Review, x.AssignedUserIds, x.RecordedByIds, x.RoomIds, x.OrganizingUnitId, x.ResultApprovedBy)), page, size, ct);
    }
    private async Task<Inventory> InventoryExists(CurrentAccess a, Guid id, string permission, CancellationToken ct)
    {
        var inv = await db.Inventories.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessError(404, "Không tìm thấy đợt kiểm kê.");
        if (permission == "inventories.read") {
            if (!inv.UnitIds.Any(unit => Scope(a, permission).Allows(unit)) && !Scope(a, permission).Allows(inv.UnitId))
                throw new BusinessError(403, "Không có quyền xem đợt kiểm kê này.");
        } else Permit(a, permission, inv.UnitId);
        return inv;
    }
    private static void Open(Inventory inv)
    {
        RequireReview(inv);
        if (inv.Status != "open") throw new BusinessError(409, "Đợt kiểm kê đã chốt. Không được sửa kết quả hoặc ảnh.");
    }
    private static void RequireRecorder(CurrentAccess a, Inventory inv)
    {
        if (!inv.AssignedUserIds.Contains(a.UserId))
            throw new BusinessError(403, "Chỉ người được Phòng Thiết bị phân công trong đợt này được ghi nhận kiểm kê.");
        inv.RecordedByIds = inv.RecordedByIds.Append(a.UserId).Distinct().ToArray();
    }
    public async Task<InventoryDetail> InventoryDetail(CurrentAccess a, Guid id, CancellationToken ct)
    {
        var inv = await InventoryExists(a, id, "inventories.read", ct);
        var scope = Scope(a, "inventories.read");
        var items = await db.InventoryItems.AsNoTracking().Where(x => x.InventoryId == id && (scope.AllUnits || scope.UnitIds.Contains(x.UnitId)))
            .OrderByDescending(x => x.IsActive).ThenBy(x => x.Name).Select(x => new ItemView(x.Id, x.AssetId, x.UnitId, x.Name,
                x.ExpectedStatus, x.IsActive, x.Result, x.ActualStatus, x.ObservedRoomId, x.Note,
                db.InventoryAttachments.Where(f => f.ItemId == x.Id).Select(f => f.Id).ToArray(),
                db.Rooms.Where(room => room.Id == x.ObservedRoomId).Select(room => room.Code + " · " + room.Name).FirstOrDefault(),
                db.Assets.Where(asset => asset.Id == x.AssetId).Select(asset => asset.Code).FirstOrDefault(),
                db.Assets.Where(asset => asset.Id == x.AssetId).Select(asset => asset.Price).FirstOrDefault(), x.ExpectedRoomId, x.Resolution, x.ResolvedBy)).ToArrayAsync(ct);
        var extras = await db.InventoryExtras.AsNoTracking().Where(x => x.InventoryId == id).OrderBy(x => x.CreatedAt).ToArrayAsync(ct);
        var rooms = inv.RoomIds.Length == 0 ? new[] { inv.RoomId } : inv.RoomIds;
        var names = await db.Rooms.Where(x => rooms.Contains(x.Id)).OrderBy(x => x.Code).Select(x => x.Code + " · " + x.Name).ToArrayAsync(ct);
        var creator = await db.Users.Where(u => u.Id == inv.CreatorId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var finalizer = await db.Users.Where(u => u.Id == inv.FinalizedBy).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        return new(inv, items, extras, string.Join(", ", names), creator, finalizer);
    }
    public async Task<Inventory> SaveInventory(CurrentAccess a, Guid? id, InventoryInput input, CancellationToken ct)
    {
        RequireEquipment(a); Permit(a, "inventories.organize", input.UnitId);
        var rooms = (input.RoomIds is { Length: > 0 } ? input.RoomIds : new[] { input.RoomId }).Distinct().ToArray();
        if (rooms.Length == 0 || rooms.Length > 100 || rooms.Contains(Guid.Empty)) throw new BusinessError(400, "Chọn từ 1 đến 100 phòng kiểm kê.");
        var people = (input.AssignedUserIds ?? []).Distinct().ToArray();
        if (people.Length == 0 || people.Length > 30) throw new BusinessError(400, "Phải phân công ít nhất một người kiểm kê.");
        var validIds = await db.Users.Where(u => u.IsActive && people.Contains(u.Id) && db.RoleGrants.Any(g => g.UserId == u.Id &&
            (g.RoleCode == "inventory" || g.RoleCode == "equipment_officer" || g.RoleCode == "manager" || g.RoleCode == "admin"))).Select(u => u.Id).ToArrayAsync(ct);
        if (validIds.Length != people.Length) throw new BusinessError(400, "Người được phân công phải là tài khoản kiểm kê hoặc cán bộ Phòng Thiết bị đang hoạt động.");
        await using var tx = await Begin(ct, async () => (await InventoryLocks(id, null, ct)).Concat(rooms.Select(RoomKey)).ToArray());
        if (id is { } key)
        {
            var inv = await InventoryExists(a, key, "inventories.update", ct); Version(inv, input.Version);
            if (inv.Status != "open" || inv.Review.Stage is "result_pending" or "result_approved") throw new BusinessError(409, "Kết quả đã gửi duyệt hoặc đã chốt.");
            var oldRooms = inv.RoomIds.Length == 0 ? new[] { inv.RoomId } : inv.RoomIds;
            if (!rooms.Order().SequenceEqual(oldRooms.Order())) throw new BusinessError(409, "Không đổi phạm vi phòng sau khi lập đợt.");
            var previous = inv.AssignedUserIds;
            inv.Name = Text(input.Name, 2, 200, "Tên đợt"); inv.AssignedUserIds = people;
            Touch(inv); Audit(a, "Inventory", key, "assign", new { previous, people, inv.Name });
            return await Finish(tx, inv, ct);
        }
        Permit(a, "inventories.create", input.UnitId);
        await UnitExists(input.UnitId, ct);
        foreach (var room in rooms) await RoomExists(room, ct);
        var assets = await db.Assets.Where(x => x.RoomId != null && rooms.Contains(x.RoomId.Value) && x.Status != "unverified" && x.Status != "liquidated").OrderBy(x => x.Id).ToArrayAsync(ct);
        if (assets.Length == 0 || assets.Length > 1000) throw new BusinessError(400, "Phạm vi phải có từ 1 đến 1.000 thiết bị. Hãy chia đợt lớn thành các đợt nhỏ.");
        if (assets.Any(x => !Scope(a, "inventories.create").Allows(x.UnitId))) throw new BusinessError(403, "Không đủ phạm vi tổ chức kiểm kê.");
        await NoOverlap(assets.Select(x => x.Id).ToArray(), null, ct);
        var header = new Inventory { Name = Text(input.Name, 2, 200, "Tên đợt"), RoomId = rooms[0], RoomIds = rooms,
            UnitId = input.UnitId, UnitIds = assets.Select(x => x.UnitId).Distinct().ToArray(), CreatorId = a.UserId,
            AssignedUserIds = people, OrganizingUnitId = EquipmentOffice, Review = new() { Stage = "school_pending" } };
        db.Inventories.Add(header); db.InventoryItems.AddRange(assets.Select(x => Snapshot(header.Id, x)));
        Audit(a, "Inventory", header.Id, "create", new { rooms, people, count = assets.Length });
        return await Finish(tx, header, ct);
    }
    private static InventoryItem Snapshot(Guid id, Asset asset) => new() { InventoryId = id, AssetId = asset.Id, UnitId = asset.UnitId,
        Name = asset.Name, ExpectedStatus = asset.Status, ExpectedVersion = asset.Version, ExpectedRoomId = asset.RoomId };
    private async Task NoOverlap(Guid[] assets, Guid? excluding, CancellationToken ct)
    {
        if (await db.InventoryItems.AnyAsync(x => x.IsActive && assets.Contains(x.AssetId) && x.InventoryId != excluding &&
            db.Inventories.Any(i => i.Id == x.InventoryId && i.Status == "open"), ct)) throw new BusinessError(409, "Có thiết bị đang thuộc một đợt kiểm kê chưa chốt.");
    }
    public async Task<Inventory> RecordInventory(CurrentAccess a, Guid id, InventoryRecordInput input, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.record", ct); Version(inv, input.Version); Open(inv); RequireRecorder(a, inv);
        if (input.Items is null || input.Items.Length == 0 || input.Items.Length > 1000 || input.Items.Select(x => x.Id).Distinct().Count() != input.Items.Length)
            throw new BusinessError(400, "Danh sách ghi nhận trống, quá lớn hoặc trùng dòng.");
        var ids = input.Items.Select(x => x.Id).ToArray();
        var items = await db.InventoryItems.Where(x => x.InventoryId == id && x.IsActive && ids.Contains(x.Id)).ToArrayAsync(ct);
        if (items.Length != ids.Length) throw new BusinessError(400, "Dòng ghi nhận không thuộc đợt kiểm kê.");
        foreach (var update in input.Items)
        {
            var item = items.Single(x => x.Id == update.Id); Permit(a, "inventories.record", item.UnitId);
            if (update.Result is not (null or "present" or "missing" or "broken") || update.ActualStatus is not (null or "good" or "broken" or "repair" or "retired"))
                throw new BusinessError(400, "Kết quả kiểm kê không hợp lệ. Thiết bị thừa phải ghi nhận ở danh sách riêng.");
            if (update.ObservedRoomId is { } room) await RoomExists(room, ct);
            Audit(a, "Inventory", id, "record_line", new { item.Id, previous = new { item.Result, item.ActualStatus, item.ObservedRoomId, item.Note }, next = update });
            item.Result = update.Result; item.ActualStatus = update.Result == "missing" ? null : update.ActualStatus;
            item.ObservedRoomId = update.Result == "missing" ? null : update.ObservedRoomId; item.Note = Text(update.Note, 0, 2000, "Ghi chú");
            item.Resolution = ""; item.ResolvedBy = null; item.ResolvedAssetVersion = null;
        }
        inv.RecordedByIds = inv.RecordedByIds.Append(a.UserId).Distinct().ToArray(); inv.ResultApprovedBy = null;
        Touch(inv); return await Finish(tx, inv, ct);
    }
    public async Task<Inventory> SyncInventory(CurrentAccess a, Guid id, VersionInput input, CancellationToken ct)
    {
        RequireEquipment(a);
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.update", ct); Version(inv, input.Version); Open(inv);
        // Snapshot is the signed baseline. A sync must never erase the discrepancy it is meant to detect.
        throw new BusinessError(409, "Danh sách theo sổ được giữ nguyên để đối chiếu. Ghi nhận chênh lệch và kết luận xử lý; không đồng bộ để làm khớp số liệu.");
    }
    public async Task<Inventory> ResolveItem(CurrentAccess a, Guid itemId, ExtraInput input, CancellationToken ct)
    {
        RequireEquipment(a);
        await using var tx = await Begin(ct, () => ItemLocks(itemId, ct));
        var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId, ct) ?? throw new BusinessError(404, "Không tìm thấy dòng kiểm kê.");
        var inv = await InventoryExists(a, item.InventoryId, "inventories.resolve", ct); Version(inv, input.Version); Open(inv);
        if (item.Result == null) throw new BusinessError(409, "Chưa có kết quả kiểm kê thực tế.");
        var asset = await AssetExists(item.AssetId, ct);
        item.Resolution = Text(input.Description, 5, 2000, "Kết luận và biện pháp xử lý chênh lệch");
        item.ResolvedBy = a.UserId; item.ResolvedAssetVersion = asset.Version;
        Touch(inv); Audit(a, "Inventory", inv.Id, "resolve_line", new { item.Id, item.Resolution, item.ResolvedBy });
        return await Finish(tx, inv, ct);
    }
    private async Task ValidateResults(Inventory inv, CancellationToken ct)
    {
        var items = await db.InventoryItems.Where(x => x.InventoryId == inv.Id && x.IsActive).ToArrayAsync(ct);
        var ids = items.Select(x => x.AssetId).ToArray();
        var assets = await db.Assets.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (items.Length == 0 || await db.InventoryExtras.AnyAsync(x => x.InventoryId == inv.Id && !x.Resolved, ct))
            throw new BusinessError(409, "Phải có kết quả kiểm kê và kết luận xử lý toàn bộ thiết bị thừa.");
        foreach (var item in items)
        {
            if (item.Result is not ("present" or "missing" or "broken") || !assets.TryGetValue(item.AssetId, out var asset))
                throw new BusinessError(409, "Còn thiết bị chưa ghi nhận hoặc hồ sơ không tồn tại.");
            if (item.Result == "missing" && item.Note.Trim().Length < 5 || item.Result != "missing" && (item.ActualStatus == null || item.ObservedRoomId == null)
                || item.Result == "broken" && item.ActualStatus != "broken")
                throw new BusinessError(409, "Thiết bị có mặt phải có tình trạng và vị trí; thiết bị thiếu phải có giải trình; kết quả hỏng phải ghi tình trạng hỏng.");
            var mismatch = item.Result == "missing" || item.ActualStatus != item.ExpectedStatus || item.ObservedRoomId != item.ExpectedRoomId
                || asset.Version != item.ExpectedVersion || asset.UnitId != item.UnitId;
            if (mismatch && (item.Resolution.Trim().Length < 5 || item.ResolvedBy == null || item.ResolvedAssetVersion != asset.Version))
                throw new BusinessError(409, "Còn chênh lệch chưa được Phòng Thiết bị kết luận hoặc hồ sơ thay đổi sau khi xử lý. Kiểm tra lại từng dòng.");
        }
    }
    public async Task<Inventory> SubmitInventory(CurrentAccess a, Guid id, VersionInput input, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.record", ct); Version(inv, input.Version); Open(inv); RequireRecorder(a, inv);
        await ValidateResults(inv, ct);
        if (inv.RecordedByIds.Length == 0) throw new BusinessError(409, "Chưa có người ghi nhận kiểm kê.");
        inv.SubmittedAt = DateTimeOffset.UtcNow; inv.Review.Stage = "result_pending";
        Touch(inv); Audit(a, "Inventory", id, "submit_results", new { inv.SubmittedAt }); return await Finish(tx, inv, ct);
    }
    public async Task<Inventory> FinalizeInventory(CurrentAccess a, Guid id, VersionInput input, CancellationToken ct)
    {
        RequireEquipment(a);
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.finalize", ct); Version(inv, input.Version);
        if (inv.Status != "open" || inv.Review.Stage != "result_approved" || inv.ResultApprovedBy == null)
            throw new BusinessError(409, "Kết quả phải được người có thẩm quyền độc lập phê duyệt trước khi chốt.");
        if (inv.RecordedByIds.Contains(a.UserId)) throw new BusinessError(403, "Người ghi nhận không được tự chốt kết quả kiểm kê.");
        await ValidateResults(inv, ct);
        inv.Status = "finalized"; inv.FinalizedBy = a.UserId; inv.FinalizedAt = DateTimeOffset.UtcNow;
        Touch(inv); Audit(a, "Inventory", id, "finalize", new { inv.ResultApprovedBy, inv.FinalizedAt }); return await Finish(tx, inv, ct);
    }
    public async Task DeleteInventory(CurrentAccess a, Guid id, Guid version, CancellationToken ct)
    {
        RequireEquipment(a);
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.delete", ct); Version(inv, version);
        if (inv.Status != "open" || inv.Review.Stage != "school_pending" || inv.RecordedByIds.Length > 0)
            throw new BusinessError(409, "Chỉ xóa kế hoạch chưa duyệt, chưa ghi nhận. Hồ sơ đã thực hiện phải được giữ để tra cứu.");
        await db.InventoryItems.Where(x => x.InventoryId == id).ExecuteDeleteAsync(ct); db.Inventories.Remove(inv);
        Audit(a, "Inventory", id, "delete_plan", new { inv.Name }); await Finish(tx, true, ct);
    }
    private async Task<(InventoryItem Item, Inventory Header)> AttachmentParent(CurrentAccess a, Guid itemId, string permission, CancellationToken ct)
    {
        var item = await db.InventoryItems.SingleOrDefaultAsync(x => x.Id == itemId, ct) ?? throw new BusinessError(404, "Không tìm thấy dòng kiểm kê.");
        var inv = await InventoryExists(a, item.InventoryId, permission, ct);
        Permit(a, permission, item.UnitId);
        if (permission == "inventories.record") RequireRecorder(a, inv);
        return (item, inv);
    }

    public async Task<Guid> Attach(CurrentAccess a, Guid itemId, Guid version, string contentType, byte[] data, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => ItemLocks(itemId, ct));
        var(item, inv) = await AttachmentParent(a, itemId, "inventories.record", ct);
        Version(inv, version);
        Open(inv);
        RequireRecorder(a, inv);
        if (!item.IsActive)
            throw new BusinessError(409, "Không thêm ảnh vào dòng đã lưu trữ.");
        await InventoryImageValidator.Validate(data, contentType, ct);
        if (await db.InventoryAttachments.CountAsync(x => x.ItemId == itemId, ct) >= 5)
            throw new BusinessError(409, "Mỗi dòng tối đa 5 ảnh.");
        var file = new InventoryAttachment
        {
            ItemId = itemId,
            ContentType = contentType,
            Content = data
        };
        db.InventoryAttachments.Add(file);
        Touch(inv);
        Audit(a, "Inventory", inv.Id, "attach", new { file.Id, itemId });
        return await Finish(tx, file.Id, ct);
    }

    public async Task<InventoryAttachment> Attachment(CurrentAccess a, Guid id, CancellationToken ct)
    {
        var meta = await db.InventoryAttachments.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.ItemId }).SingleOrDefaultAsync(ct) ?? throw new BusinessError(404, "Không tìm thấy ảnh.");
        await AttachmentParent(a, meta.ItemId, "inventories.read", ct);
        return await db.InventoryAttachments.AsNoTracking().SingleAsync(x => x.Id == id, ct);
    }

    public async Task RemoveAttachment(CurrentAccess a, Guid id, Guid version, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => AttachmentLocks(id, ct));
        var file = await db.InventoryAttachments.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessError(404, "Không tìm thấy ảnh.");
        var(_, inv) = await AttachmentParent(a, file.ItemId, "inventories.record", ct);
        Version(inv, version);
        Open(inv);
        RequireRecorder(a, inv);
        db.InventoryAttachments.Remove(file);
        Touch(inv);
        Audit(a, "Inventory", inv.Id, "detach", new { id });
        await Finish(tx, true, ct);
    }

    public async Task<Inventory> RecordExtra(CurrentAccess a, Guid id, ExtraInput input, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.record", ct);
        Version(inv, input.Version);
        Open(inv);
        RequireRecorder(a, inv);
        if (await db.InventoryExtras.CountAsync(x => x.InventoryId == id, ct) >= 100)
            throw new BusinessError(409, "Mỗi đợt tối đa 100 ghi nhận thiết bị thừa.");
        var extra = new InventoryExtra
        {
            InventoryId = id,
            Description = Text(input.Description, 5, 2000, "Mô tả thiết bị thừa")
        };
        db.InventoryExtras.Add(extra);
        Touch(inv);
        Audit(a, "Inventory", id, "extra", new { extra.Id, extra.Description });
        return await Finish(tx, inv, ct);
    }

    public async Task<Inventory> ResolveExtra(CurrentAccess a, Guid id, Guid extraId, ExtraInput input, CancellationToken ct)
    {
        await using var tx = await Begin(ct, () => InventoryLocks(id, null, ct));
        var inv = await InventoryExists(a, id, "inventories.resolve", ct);
        RequireEquipment(a);
        Version(inv, input.Version);
        Open(inv);
        var extra = await db.InventoryExtras.SingleOrDefaultAsync(x => x.InventoryId == id && x.Id == extraId, ct) ?? throw new BusinessError(404, "Không tìm thấy ghi nhận thiết bị thừa.");
        if (extra.Resolved)
            throw new BusinessError(409, "Ghi nhận đã được xử lý.");
        extra.Resolution = Text(input.Description, 5, 2000, "Kết quả xử lý");
        extra.Resolved = true;
        Touch(inv);
        Audit(a, "Inventory", id, "resolve_extra", new { extra.Id, extra.Resolution });
        return await Finish(tx, inv, ct);
    }
}
