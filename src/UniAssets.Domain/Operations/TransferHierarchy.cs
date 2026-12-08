namespace UniAssets.Domain.Operations;
/// <summary>Phòng Thiết bị có thể cấp phát trực tiếp đến đơn vị sử dụng; bên nhận xác nhận riêng.</summary>
public static class TransferHierarchy
{
    public static bool Allows(IReadOnlyDictionary<string, string?> parents, string from, string to) => parents.ContainsKey(from) && parents.ContainsKey(to);
    public static string? NextStep(IReadOnlyDictionary<string, string?> parents, string from, string to) => null;
}
