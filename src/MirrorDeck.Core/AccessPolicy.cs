namespace MirrorDeck.Core;

public enum AccessDecision
{
    Allow,
    Prompt,
    DenyBlocked,
    DenyNotAllowed
}

/// <summary>
/// Pure connection admission policy combining block-list, allow-list, and remembered-device checks.
/// </summary>
public static class AccessPolicy
{
    public static AccessDecision Evaluate(bool isBlocked, bool isTrusted, bool allowListOnly, bool askEveryTime)
    {
        if (isBlocked) return AccessDecision.DenyBlocked;
        if (allowListOnly && !isTrusted) return AccessDecision.DenyNotAllowed;
        if (isTrusted && !askEveryTime) return AccessDecision.Allow;
        return AccessDecision.Prompt;
    }
}
