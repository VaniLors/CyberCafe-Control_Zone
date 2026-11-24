namespace CyberCafe.Domain;

public enum ResourceType
{
    Pc = 0,
    Billar = 1,
    Ps5 = 2,
}

public enum ResourceSection
{
    General = 0,
    Adultos = 1,
}

public enum EmployeeRole
{
    Staff = 0,
    Owner = 1,
}

public enum SessionMode
{
    /// <summary>Se paga por adelantado un bloque de minutos.</summary>
    Prepaid = 0,

    /// <summary>Tiempo libre: se cobra al finalizar la sesión.</summary>
    Open = 1,
}

public enum SessionStatus
{
    Active = 0,
    Finished = 1,
    Cancelled = 2,
}

public enum ShiftStatus
{
    Open = 0,
    Closed = 1,
}

public enum PaymentMethod
{
    Cash = 0,
    Qr = 1,
    Card = 2,
    Other = 3,
}

public enum ProductCategory
{
    Soda = 0,
    Snack = 1,
    Alcohol = 2,
    Other = 3,
}

public enum SaleKind
{
    Session = 0,
    Product = 1,
    Manual = 2,
}

public enum CashMovementType
{
    Income = 0,
    Expense = 1,
    Withdrawal = 2,
    Adjustment = 3,
}
