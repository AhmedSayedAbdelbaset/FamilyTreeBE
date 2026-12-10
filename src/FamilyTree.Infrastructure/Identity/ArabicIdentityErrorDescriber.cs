using Microsoft.AspNetCore.Identity;

namespace FamilyTree.Infrastructure.Identity;

/// <summary>Identity validation messages in Arabic (Egyptian), shown to the user as-is.</summary>
public class ArabicIdentityErrorDescriber : IdentityErrorDescriber
{
    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };

    public override IdentityError DefaultError() => Error(nameof(DefaultError), "حصل خطأ، حاول تاني.");
    public override IdentityError DuplicateEmail(string email) => Error(nameof(DuplicateEmail), "الإيميل ده متسجل بالفعل. جرّب تسجّل دخول.");
    public override IdentityError DuplicateUserName(string userName) => DuplicateEmail(userName);
    public override IdentityError InvalidEmail(string? email) => Error(nameof(InvalidEmail), "الإيميل مكتوب غلط.");
    public override IdentityError InvalidUserName(string? userName) => InvalidEmail(userName);
    public override IdentityError InvalidToken() => Error(nameof(InvalidToken), "اللينك غير صالح أو انتهى. اطلب لينك جديد.");
    public override IdentityError PasswordMismatch() => Error(nameof(PasswordMismatch), "الباسورد غلط.");
    public override IdentityError PasswordTooShort(int length) => Error(nameof(PasswordTooShort), $"الباسورد لازم يكون {length} حروف أو أكثر.");
    public override IdentityError PasswordRequiresDigit() => Error(nameof(PasswordRequiresDigit), "الباسورد لازم يكون فيه رقم واحد على الأقل.");
    public override IdentityError LoginAlreadyAssociated() => Error(nameof(LoginAlreadyAssociated), "الحساب ده مربوط بمستخدم تاني.");
}
