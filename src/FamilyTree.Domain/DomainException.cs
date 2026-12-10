namespace FamilyTree.Domain;

/// <summary>A business rule was broken. The message is user facing (Arabic).</summary>
public class DomainException(string message) : Exception(message);
