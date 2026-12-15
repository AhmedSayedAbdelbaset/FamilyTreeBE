namespace FamilyTree.Application.Abstractions;

/// <summary>The caller has no right to do this (HTTP 403). <see cref="Code"/> tells the client why.</summary>
public class AccessDeniedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;

    public static AccessDeniedException CodeRequired() =>
        new("CodeRequired", "التعديل محتاج الكود السري. تقدر تبعت طلب بدل كده.");

    public static AccessDeniedException Expired() =>
        new("AccessExpired", "الكود السري اتغيّر. ادخل بالكود الجديد.");

    public static AccessDeniedException WrongCode() =>
        new("WrongCode", "الكود السري غلط.");

    public static AccessDeniedException OwnerOnly() =>
        new("OwnerOnly", "الحاجة دي لصاحب الشجرة بس.");

    public static AccessDeniedException OutsideBranch() =>
        new("OutsideBranch", "الشخص ده مش في الفرع اللي إنت مسؤول عنه.");
}
