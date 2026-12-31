using PakistanRouteOptimization.Core.DataAccess;
using PakistanRouteOptimization.Core.Models;

namespace PakistanRouteOptimization.Core.Services;

/// <summary>
/// Manages delivery planning separately from shortest-path calculation.
/// Uses only configured vehicle mileage and SQLite distances; never fabricates mileage or fuel prices.
/// </summary>
public sealed class DeliveryPlanningService
{
    private readonly DistanceRepository _distanceRepo;
    private readonly DistributionRepository _distribRepo;
    private readonly CustomerRepository _customerRepo;

    public DeliveryPlanningService(DatabaseContext context)
    {
        _distanceRepo = new DistanceRepository(context);
        _distribRepo = new DistributionRepository(context);
        _customerRepo = new CustomerRepository(context);
    }

    public DeliveryPlan BuildAndSavePlan(
        string planId,
        string sourceBranchId,
        IReadOnlyList<Booking> selectedBookings,
        Vehicle? assignedVehicle)
    {
        if (selectedBookings.Count == 0)
            throw new InvalidOperationException("At least one booking must be selected to create a delivery plan.");

        var stops = new List<DeliveryPlanStop>();
        double totalKm = 0;
        int order = 1;

        stops.Add(new DeliveryPlanStop
        {
            PlanId = planId,
            StopOrder = order++,
            NodeId = sourceBranchId,
            NodeType = "Branch",
            LegDistanceKm = 0
        });

        string prevNodeId = sourceBranchId;
        bool prevIsBranch = true;

        foreach (var booking in selectedBookings)
        {
            double? legKm = prevIsBranch
                ? _distanceRepo.GetBranchCustomerDistance(prevNodeId, booking.CustomerId)
                : _distanceRepo.GetCustomerDistance(prevNodeId, booking.CustomerId);

            if (!legKm.HasValue)
            {
                var cust = _customerRepo.GetById(booking.CustomerId);
                legKm = cust?.AssignedDistanceKm;
            }

            double resolvedLeg = legKm ?? 0.0;
            totalKm += resolvedLeg;

            stops.Add(new DeliveryPlanStop
            {
                PlanId = planId,
                StopOrder = order++,
                NodeId = booking.CustomerId,
                NodeType = "Customer",
                LegDistanceKm = Math.Round(resolvedLeg, 3),
                BookingId = booking.BookingId
            });

            prevNodeId = booking.CustomerId;
            prevIsBranch = false;
        }

        double? estFuel = assignedVehicle?.MileageKmPerLitre is > 0
            ? Math.Round(totalKm / assignedVehicle.MileageKmPerLitre.Value, 2)
            : null;

        var plan = new DeliveryPlan
        {
            PlanId = planId,
            SourceBranchId = sourceBranchId,
            VehicleId = assignedVehicle?.VehicleId ?? string.Empty,
            TotalEstimatedKm = Math.Round(totalKm, 3),
            ConfiguredMileage = assignedVehicle?.MileageKmPerLitre,
            EstimatedFuelLitres = estFuel,
            Status = "Planned",
            CreatedAt = DateTime.UtcNow
        };
        plan.Stops.AddRange(stops);

        _distribRepo.SaveDeliveryPlan(plan);
        return plan;
    }
}
