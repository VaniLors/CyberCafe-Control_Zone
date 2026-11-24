using CyberCafe.Contracts;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Services;

public sealed class SessionContext
{
    public EmployeeView? Employee { get; private set; }
    public ShiftSummaryView? Shift { get; private set; }
    public string? QrPaymentImageSource { get; private set; }
    public string? LogoImageSource { get; private set; }

    public int? EmployeeId => Employee?.Id;
    public bool IsOwner => Employee?.Role == EmployeeRole.Owner;

    public event Action? Changed;

    public void Set(EmployeeView employee, ShiftSummaryView? shift)
    {
        Employee = employee;
        Shift = shift;
        Changed?.Invoke();
    }

    public void UpdateEmployee(EmployeeView employee)
    {
        if (Employee == employee)
        {
            return;
        }

        Employee = employee;
        Changed?.Invoke();
    }

    public void UpdateShift(ShiftSummaryView? shift)
    {
        Shift = shift;
        Changed?.Invoke();
    }

    public void UpdateQrPaymentImage(string? imageSource)
    {
        QrPaymentImageSource = imageSource;
        Changed?.Invoke();
    }

    public void UpdateLogoImage(string? imageSource)
    {
        LogoImageSource = imageSource;
        Changed?.Invoke();
    }

    public void Clear()
    {
        Employee = null;
        Shift = null;
        QrPaymentImageSource = null;
        LogoImageSource = null;
        Changed?.Invoke();
    }
}
