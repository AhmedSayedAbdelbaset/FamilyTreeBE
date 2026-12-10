namespace FamilyTree.Application.Abstractions;

public class NotFoundException(string message) : Exception(message)
{
    public static NotFoundException Family() => new("العائلة غير موجودة.");
    public static NotFoundException Person() => new("الشخص غير موجود.");
}
