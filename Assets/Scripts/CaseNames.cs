/// <summary>
/// The names of the cases and boxes bought with Tokens (online-server/tokens.py), by the case id a case-only item names
/// in its "fromCase" (skin.json) or its glove's FromCase: what the game shows where it says where an item comes from
/// ("White box"). The server sends the same names with the cases themselves.
/// </summary>
public static class CaseNames
{
    public static string Of(string caseId)
    {
        switch (caseId)
        {
            case "ice": return "Ice case";
            case "knife": return "Knife box";
            case "white": return "White box";
            case "ls": return "LS box";
            case "gloves": return "Glove box";
            case "neon": return "Neon case";
            case "old": return "Old case";
            default: return "a case";
        }
    }
}
