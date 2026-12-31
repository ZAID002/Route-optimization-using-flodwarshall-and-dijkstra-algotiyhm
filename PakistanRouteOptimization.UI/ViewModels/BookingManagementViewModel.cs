using System.Collections.ObjectModel;
using System.Windows.Input;
using PakistanRouteOptimization.Core.Models;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Services;
using PakistanRouteOptimization.UI.ViewModels.Base;

namespace PakistanRouteOptimization.UI.ViewModels;

public sealed class BookingManagementViewModel : ViewModelBase
{
    private readonly AppWorkspaceService _workspace;
    private readonly IDialogService _dialogService;

    private string _selectedCityHub = "All Cities";
    private Customer? _selectedCustomer;
    private string _orderDetails = string.Empty;
    private string _weightText = string.Empty;
    private string _volumeText = string.Empty;
    private string _valuePkrText = string.Empty;
    private string _selectedPriority = "Normal";
    private string _searchText = string.Empty;

    public override AppScreen ScreenId => AppScreen.BookingManagement;
    public override string PageTitle => "Booking Management";
    public override string Breadcrumb => "Home / Distribution / Booking Management";
    public override string Subtitle => "Create & manage customer bookings linked to MS SQL Branches & Customers";

    public ObservableCollection<string> CityHubOptions { get; } = new();
    public ObservableCollection<Customer> CustomerChoices { get; } = new();
    public ObservableCollection<string> PriorityOptions { get; } = new() { "Low", "Normal", "High", "Urgent" };
    public ObservableCollection<Booking> Bookings { get; } = new();

    public string SelectedCityHub
    {
        get => _selectedCityHub;
        set { if (SetProperty(ref _selectedCityHub, value)) ReloadCustomers(); }
    }

    public Customer? SelectedCustomer { get => _selectedCustomer; set => SetProperty(ref _selectedCustomer, value); }
    public string OrderDetails { get => _orderDetails; set => SetProperty(ref _orderDetails, value); }
    public string WeightText { get => _weightText; set => SetProperty(ref _weightText, value); }
    public string VolumeText { get => _volumeText; set => SetProperty(ref _volumeText, value); }
    public string ValuePkrText { get => _valuePkrText; set => SetProperty(ref _valuePkrText, value); }
    public string SelectedPriority { get => _selectedPriority; set => SetProperty(ref _selectedPriority, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) ReloadBookings(); } }

    public ICommand CreateBookingCommand { get; }
    public ICommand MarkPlannedCommand { get; }
    public ICommand CancelBookingCommand { get; }

    public BookingManagementViewModel(AppWorkspaceService workspace, IDialogService dialogService)
    {
        _workspace = workspace;
        _dialogService = dialogService;

        CreateBookingCommand = new RelayCommand(CreateBooking);
        MarkPlannedCommand = new RelayCommand(p => UpdateStatus(p as Booking, "Planned"));
        CancelBookingCommand = new RelayCommand(p => UpdateStatus(p as Booking, "Cancelled"));

        _workspace.DatabaseChanged += (_, _) => ReloadAll();
        ReloadAll();
    }

    public override void OnNavigatedTo() => ReloadAll();

    private void ReloadAll()
    {
        CityHubOptions.Clear();
        CityHubOptions.Add("All Cities");
        foreach (var c in _workspace.Cities.GetAll()) CityHubOptions.Add(c.CityHub);
        if (!CityHubOptions.Contains(SelectedCityHub)) _selectedCityHub = "All Cities";
        OnPropertyChanged(nameof(SelectedCityHub));
        ReloadCustomers();
        ReloadBookings();
    }

    private void ReloadCustomers()
    {
        CustomerChoices.Clear();
        foreach (var c in _workspace.Customers.Query(cityHub: SelectedCityHub, limit: 300))
            CustomerChoices.Add(c);
        SelectedCustomer = CustomerChoices.FirstOrDefault();
    }

    private void ReloadBookings()
    {
        var q = SearchText?.Trim() ?? string.Empty;
        Bookings.Clear();
        foreach (var b in _workspace.Distribution.GetBookings())
        {
            if (string.IsNullOrEmpty(q) ||
                b.BookingId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.CustomerId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.AssignedBranchId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.OrderDetails.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                Bookings.Add(b);
            }
        }
    }

    private void CreateBooking()
    {
        if (SelectedCustomer is null)
        {
            _dialogService.ShowToast("Select Customer", "Import dataset and choose a customer first.", NotificationKind.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(OrderDetails))
        {
            _dialogService.ShowToast("Missing Order Details", "Enter order/stock description for the booking.", NotificationKind.Warning);
            return;
        }

        double? weight = double.TryParse(WeightText, out double w) && w >= 0 ? w : null;
        double? vol = double.TryParse(VolumeText, out double v) && v >= 0 ? v : null;
        decimal? val = decimal.TryParse(ValuePkrText, out decimal pkr) && pkr >= 0 ? pkr : null;

        var booking = new Booking
        {
            BookingId = $"BK-{DateTime.UtcNow:yyyyMMddHHmmss}",
            CustomerId = SelectedCustomer.CustomerId,
            AssignedBranchId = SelectedCustomer.AssignedBranch,
            OrderDetails = OrderDetails.Trim(),
            WeightKg = weight,
            VolumeM3 = vol,
            OrderValuePkr = val,
            Priority = SelectedPriority,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow
        };

        _workspace.Distribution.UpsertBooking(booking);
        OrderDetails = string.Empty;
        WeightText = string.Empty;
        VolumeText = string.Empty;
        ValuePkrText = string.Empty;
        _workspace.NotifyDatabaseChanged();
        ReloadBookings();
        _dialogService.ShowToast("Booking Saved", $"Booking {booking.BookingId} saved for {booking.CustomerId} ({booking.AssignedBranchId}).", NotificationKind.Success);
    }

    private void UpdateStatus(Booking? booking, string nextStatus)
    {
        if (booking is null) return;
        booking.Status = nextStatus;
        _workspace.Distribution.UpsertBooking(booking);
        _workspace.NotifyDatabaseChanged();
        ReloadBookings();
        _dialogService.ShowToast("Booking Updated", $"{booking.BookingId} marked {nextStatus}.", NotificationKind.Info);
    }
}
