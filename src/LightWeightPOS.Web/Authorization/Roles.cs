namespace LightWeightPOS.Authorization;

public static class Roles
{
    public const string Administrator = "Administrator";
    public const string Manager = "Manager";
    public const string Cashier = "Cashier";

    public static readonly string[] All = [Administrator, Manager, Cashier];

    /// <summary>Roles allowed to manage catalogue, inventory and view analytics.</summary>
    public const string Management = Administrator + "," + Manager;
}
