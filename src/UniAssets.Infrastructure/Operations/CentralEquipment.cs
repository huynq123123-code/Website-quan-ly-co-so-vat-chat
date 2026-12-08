using UniAssets.Application;
using UniAssets.Application.Authorization;
namespace UniAssets.Infrastructure.Operations;
public abstract partial class OperationModule
{
    public const string EquipmentOffice = "P_THIETBI";
    protected static void RequireEquipment(CurrentAccess a) {
        if (!a.HasPermission("equipment.manage"))
            throw new BusinessError(403, "Chỉ Phòng Thiết bị được quản lý hồ sơ, cấp phát và điều chuyển thiết bị.");
    }
}
