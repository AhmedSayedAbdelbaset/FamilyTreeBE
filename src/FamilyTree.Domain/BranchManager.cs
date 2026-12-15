namespace FamilyTree.Domain;

/// <summary>
/// A family member the tree owner trusts with one or more branches. A branch is a person
/// (its head) and all his descendants. By default it's the manager's own branch; the owner
/// can add more, e.g. his father's and grandfather's branches.
/// He has his own secret code and e-mail; removing him only marks the row.
/// </summary>
public class BranchManager
{
    private BranchManager() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }

    /// <summary>The manager himself (a person in the tree).</summary>
    public Guid PersonId { get; private set; }

    public string Email { get; private set; } = string.Empty;
    public string CodeHash { get; private set; } = string.Empty;

    /// <summary>Bumped when the code changes, so access given with the old code stops working.</summary>
    public int CodeStamp { get; private set; }

    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? RemovedAt { get; private set; }

    public List<ManagedBranch> Branches { get; private set; } = [];

    public bool IsActive => RemovedAt is null;

    /// <param name="branchHeads">Heads of the branches he manages; empty = his own branch.</param>
    public static BranchManager Create(Guid familyId, Guid personId, string email, string codeHash, IEnumerable<Guid> branchHeads)
    {
        var manager = new BranchManager { FamilyId = familyId, PersonId = personId };
        manager.SetEmail(email);
        manager.SetCode(codeHash);
        manager.SetBranches(branchHeads);
        return manager;
    }

    public void SetEmail(string email) => Email = Guard.Email(email);

    public void SetCode(string codeHash)
    {
        if (string.IsNullOrWhiteSpace(codeHash)) throw new DomainException("الكود السري مطلوب.");
        CodeHash = codeHash;
        CodeStamp++;
    }

    /// <summary>Replaces the branches he manages. Empty = only his own branch.</summary>
    public void SetBranches(IEnumerable<Guid> branchHeads)
    {
        var heads = branchHeads.Distinct().ToList();
        if (heads.Count == 0) heads.Add(PersonId);

        Branches.RemoveAll(b => !heads.Contains(b.HeadPersonId));
        foreach (var head in heads.Where(h => Branches.All(b => b.HeadPersonId != h)))
            Branches.Add(new ManagedBranch(Id, head));
    }

    public void Remove() => RemovedAt = DateTime.UtcNow;
}

/// <summary>One branch (a head and all his descendants) that a manager looks after.</summary>
public class ManagedBranch
{
    private ManagedBranch() { }

    internal ManagedBranch(Guid managerId, Guid headPersonId)
    {
        ManagerId = managerId;
        HeadPersonId = headPersonId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ManagerId { get; private set; }
    public Guid HeadPersonId { get; private set; }
}
