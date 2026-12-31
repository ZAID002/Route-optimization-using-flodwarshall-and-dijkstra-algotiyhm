# Pakistan-Wide Branch & Customer Route Optimization System

**Project type:** Windows desktop application\
**Technology:** C# WPF, .NET 8 or supported .NET LTS, MVVM, SQLite\
**Currency/unit:** PKR / kilometres\
**Status:** Requirements and implementation specification

## 1. Project Overview

A desktop application for planning delivery journeys between a Head
Office (H.O.), branches, and customers. Every location is represented as
a node in a weighted graph; available distances are represented as
weighted edges. The user chooses a starting point, delivery stops, and
destination/return rule. The system calculates a suitable visit sequence
and compares distance, estimated fuel cost, and estimated travel time.

The application must not force a fixed route order. Geographic
coordinates, map tiles, and map routing are not required for this
graph-based project.

## 2. Main Objectives

-   Import and validate the supplied distance-matrix CSV files.
-   Represent H.O., branches, and customers as graph nodes.
-   Allow flexible selection of start point, branches, customers,
    orders, and destination.
-   Optimize the visit order for selected stops.
-   Recommend a suitable vehicle or allow manual selection.
-   Consider weight, volume, capacity, fuel average, fuel price,
    distance, cost, and time.
-   Save route history and generate reports.
-   Demonstrate graph algorithms and dynamic programming concepts.

## 3. Scope and Business Rules

### Locations

Location types: H.O., Branch, Customer. Each must have a unique ID.
Branch/customer names and administrative details must come from verified
data or user entry. Never fabricate missing details.

### Flexible route planning

The user can: 1. Start from H.O. or any active branch. 2. Select
multiple branches and/or customers. 3. Select orders associated with
customers. 4. Choose to return to the start or finish at a selected
destination. 5. Select automatic vehicle recommendation or a vehicle
manually. 6. Generate an optimized route.

Illustrative route:
`H.O. → Branch A → Customer 1 → Customer 2 → Branch B → H.O.` This is an
example only, not a fixed sequence.

Support flexible stop order first. A branch-grouped rule (visit a
branch's selected customers before moving to another branch) is an
optional precedence constraint and must be implemented/tested
separately; it is not ordinary unconstrained TSP.

Initial release focuses on one vehicle per route. Multi-vehicle
dispatch/VRP is a future extension unless formally added to scope.

## 4. Required Screens

### Screen 1 --- Dashboard

Show total branches, customers, vehicles, pending/available orders,
routes generated, recent routes, and quick actions (Add Order, Import
Distance Data, Plan Route). All counts must come from the database, not
hardcoded values.

### Screen 2 --- Location Management

Tabs/sections: H.O., Branches, Customers.

Branch fields: Branch ID, name, province, city, district, area, optional
address, active status.\
Customer fields: Customer ID, name, province, city, district, area,
optional address, optional assigned branch, active status.

Actions: add, edit, deactivate, search, filter, CSV import/export, and
branch-wise customer distribution. Unknown values remain
blank/unverified.

### Screen 3 --- Order Management

Fields: Order ID, Customer ID, Branch ID, order value (PKR), quantity,
total weight (kg), total volume (m³), priority, order date, status,
optional delivery window and service/loading time.

Actions: create/edit/cancel, search/filter, select multiple orders, view
details. Order value is not weight. Do not choose vehicles based on
monetary value alone.

### Screen 4 --- Vehicle Management

Vehicle types: Bike, Loader Rickshaw, Pickup, Truck.

Fields: Vehicle ID, type, fuel type, max weight (kg), max volume (m³),
fuel average (km/litre), optional fixed/operating cost, availability,
notes.

Actions: add/edit/deactivate, update capacity/average, mark
available/unavailable, view usage. Do not hardcode assumed capacity or
mileage.

### Screen 5 --- Fuel & Cost Settings

Editable values: petrol/diesel price per litre, vehicle fuel average,
driver cost/hour, maintenance cost/km, toll/other costs, optimization
weights. Default balanced weights: distance 40%, cost 40%, time 20%;
editable and must total 100%. Fuel rates must not be permanently
hardcoded.

### Screen 6 --- Graph & Distance Management

Import: - `Branch_branch_km.csv` - `Branch_customer_km.csv` -
`Customer_customer_km.csv`

Features: CSV preview, dynamic header parsing, ID/dimension validation,
numeric and negative-value validation, missing-value detection,
diagonal/symmetry checks where applicable, duplicate/unknown ID
reporting, distance lookup, node/edge counts, import status, and graph
visualization.

Nodes: H.O., branches, customers. Edges: available pairwise distances in
kilometres. Use an adjacency list where suitable and create a
selected-stop distance matrix for route optimization.

**Critical:** Determine whether CSV values are direct road-edge
distances or already-computed pairwise shortest distances. If they are
already shortest-path distances, running Dijkstra/Floyd--Warshall on
them may be redundant. Do not claim they are road distances until their
source/method is verified. Missing edges must not be treated as zero.

### Screen 7 --- Route Planner

Inputs: - Start: H.O. or any active branch. - Selected branches,
customers and/or orders. - Destination: return to start or finish at a
selected branch/customer. - Vehicle mode: automatic recommendation or
manual selection. - Objective: Balanced (distance + cost + time). -
Optional branch-grouped visit rule.

Actions: search/filter locations, select multiple/all/clear, choose
settings, Generate Optimized Route.

Workflow: validate selection → load selected distances → construct
graph/matrix → validate vehicle → calculate route candidates → calculate
distance/fuel/cost/time → rank candidates → show route and explanation.
If no valid route/vehicle exists, show why.

### Screen 8 --- Optimization Results

Show selected stop count, recommended/selected vehicle, total distance,
estimated time, fuel required, fuel cost, total operating cost, and
optimization score. Show ordered route sequence. Actions: view graph,
compare eligible vehicles, save route, export report, new route.
Comparison should include capacity eligibility, distance, fuel, cost,
and time where available.

### Screen 9 --- Reports & History

Route history; distance by period; estimated fuel consumption and costs;
vehicle utilization; branch-wise customer distribution; route
comparison. Search/filter by date, vehicle, branch, status. Export CSV
and optionally PDF. Label calculations as estimates if no real trip
telemetry exists.

### Screen 10 --- Settings

Database backup/restore, currency PKR, distance km, time hours/minutes,
default weights, fuel/cost defaults, import preferences. Validate backup
files and confirm before overwriting data.

## 5. Dataset Notes

Initial inspection of the supplied CSVs reported the following counts;
revalidate during actual import:

  File                          Rows   Distance columns          Values
  -------------------------- ------- ------------------ ---------------
  Branch_branch_km.csv            66                 66           4,356
  Branch_customer_km.csv          66              1,320          87,120
  Customer_customer_km.csv     1,320              1,320       1,742,400
  **Total**                                               **1,833,876**

Expected matrix format (illustrative only):

``` csv
Branch_ID,B001,B002,B003
B001,0,14.619,20.157
B002,14.619,0,12.500
B003,20.157,12.500,0
```

Importer must parse headers dynamically. Produce a validation report:
filename, import date, dimensions, number of values, unknown/duplicate
IDs, missing/non-numeric/negative values, diagonal/symmetry checks,
units, source, and provenance status. Preserve originals and record
metadata. Never silently replace missing distances with zero.

## 6. Algorithms and Optimization

### Graph representation

Use an adjacency list for graph operations. Build a selected-stop
distance matrix for multi-stop optimization.

### Dijkstra

Use for shortest path from a source in a graph with non-negative edge
weights. With adjacency list and priority queue, expected complexity is
approximately `O((V + E) log V)`. Dijkstra alone does not solve the
multi-stop visit-order problem.

### Floyd--Warshall (optional)

Use for all-pairs shortest paths on an underlying direct-edge graph.
Complexity: `O(V³)` time and `O(V²)` space. Do not rerun over a matrix
that already contains all-pairs shortest distances without
justification.

### Held--Karp Dynamic Programming

Use for an optimal visit order among a manageable number of selected
stops (TSP-style). Support selected start, return-to-start, and fixed
final destination. Complexity: `O(n² × 2ⁿ)` time and `O(n × 2ⁿ)` memory.
Set a practical configurable stop limit and explain it to users.

### Nearest-neighbour heuristic

Optional fast comparison/fallback for larger selections. It is not
guaranteed globally optimal; label it as heuristic.

### Balanced score

Normalize distance, cost, and time before combining:

`Score = (Wd × NormalizedDistance) + (Wc × NormalizedCost) + (Wt × NormalizedTime)`

Default: `Wd=0.40`, `Wc=0.40`, `Wt=0.20`; weights sum to 1. Lower is
better. Document normalization. Avoid unexplained double-counting: fuel
cost is derived from distance and fuel average; time is derived from
distance, speed assumptions, and service time.

## 7. Vehicle Eligibility and Calculations

A vehicle is eligible only if available and its maximum weight and
volume are sufficient for the selected orders. Missing weight/volume
must not be assumed to fit. Order value may be used as a separate
configurable business-policy threshold, never as a substitute for
physical capacity.

Automatic recommendation: evaluate each eligible vehicle, calculate
fuel/cost/time, calculate balanced score, and recommend the lowest valid
score. Explain the recommendation. Manual selection must still validate
capacity and availability.

Formulas:

``` text
FuelRequiredLitres = TotalDistanceKm / FuelAverageKmPerLitre
FuelCostPKR = FuelRequiredLitres * FuelPricePerLitre
DriverCost = EstimatedTravelHours * DriverCostPerHour
MaintenanceCost = TotalDistanceKm * MaintenanceCostPerKm
TotalCost = FuelCost + DriverCost + MaintenanceCost + TollCost
TravelHours = TotalDistanceKm / AverageSpeedKmPerHour
TotalEstimatedTime = TravelHours + TotalServiceTime
```

Optional costs absent from settings should be shown as not configured,
not silently treated as known zero. Average speed must be configurable
or explicitly labelled as an assumption. Estimated time is not live
traffic time.

## 8. Database Design

Use SQLite. Suggested logical tables:

  Table            Purpose
  ---------------- ----------------------------------------------------------
  Locations        H.O., branches, customers, type and unique ID
  DistanceMatrix   Imported pairwise distances and source metadata
  Orders           Customer orders, value, weight, volume, priority, status
  Vehicles         Type, fuel, capacities, average, availability
  FuelSettings     Fuel prices and operating-cost rates
  RouteHistory     Route summary, settings, date, result
  RouteStops       Ordered stops for each saved route
  CostBreakdown    Fuel, driver, maintenance, toll, total
  AppSettings      Weights, units, preferences

Use primary/foreign keys, unique external IDs, transactions for imports,
and repository abstractions. Save algorithm name, weights, and
assumptions with each route.

## 9. Architecture

``` text
WPF Presentation (Views, ViewModels, Commands, Controls)
                  |
Application / Business Services
(Location, Order, Vehicle, Route, Cost, Reporting)
                  |
Algorithm Layer
(Graph Builder, Dijkstra, optional Floyd-Warshall,
 Held-Karp DP, optional Nearest-Neighbour)
                  |
Data Access
(SQLite Repositories, CSV Import/Validation, Backup)
```

Keep UI, algorithms, services, and database code separate. Use MVVM; do
not put business logic in code-behind. Run large imports and
calculations asynchronously so the UI does not freeze.

## 10. Recommended Technology

  Area              Technology
  ----------------- -----------------------------------------------------
  Desktop UI        C# WPF
  Runtime           .NET 8 or supported .NET LTS
  Architecture      MVVM
  Database          SQLite / Microsoft.Data.Sqlite
  CSV               CsvHelper or equivalent
  Graph view        WPF Canvas/custom control or suitable graph library
  Charts            LiveCharts2 (optional)
  PDF               Maintained .NET PDF library (optional)
  Version control   Git/GitHub

Keep dependencies minimal and compatible with the selected .NET target.

## 11. Validation and Testing

**CSV/graph:** valid imports; malformed headers; duplicate IDs; missing,
negative, and non-numeric distances; symmetry/diagonal checks;
disconnected nodes; large imports without UI freeze.

**Algorithms:** Dijkstra expected path and disconnected graph tests;
Held--Karp optimality on small known examples; return and
fixed-destination tests; stop-limit behaviour; heuristic clearly
labelled.

**Vehicle/cost:** reject insufficient weight/volume; exclude unavailable
vehicles; verify fuel/cost formulas with hand calculations; handle
missing averages; manual selection cannot bypass capacity.

**UI/data:** CRUD persists after restart; filters work; saved routes
retain stop order and assumptions; backup/restore works; errors are
understandable.

## 12. Development Roadmap

1.  Create WPF solution, MVVM structure, app shell and navigation.
2.  Create SQLite schema and repositories.
3.  Implement Location Management.
4.  Implement Order Management.
5.  Implement Vehicle Management.
6.  Implement Fuel & Cost Settings.
7.  Implement CSV preview/import/validation.
8.  Build graph representation and graph screen.
9.  Implement and test Dijkstra.
10. Implement and test Held--Karp with a stop limit.
11. Implement cost/time calculations and balanced score.
12. Build Route Planner and vehicle validation.
13. Build Results, comparison, and route saving.
14. Implement Reports & History.
15. Implement Settings, backup/restore, error handling.
16. Run end-to-end tests and prepare Release build.

Build and test after every phase. Do not generate the entire application
in one unreviewed step.

## 13. Limitations / Future Work

Future enhancements may include multi-vehicle VRP, time windows,
advanced precedence constraints, GPS tracking, verified road-distance
provider integration, driver assignment, delivery status, and
actual-versus-estimated analytics. These are not part of the initial
release unless approved.

------------------------------------------------------------------------

# 14. Master Prompt for an AI Coding Agent

Copy this prompt into your IDE coding assistant. Give it this README as
the main requirements document and provide the three CSV files when it
reaches the import phase.

``` text
You are a senior C# WPF architect and developer. Build a maintainable Windows desktop application named "Pakistan-Wide Branch & Customer Route Optimization System".

Use this README as the primary specification. The application must be C# WPF with MVVM, SQLite, and a weighted-graph algorithm layer. Do not turn it into a website or mobile app. This project is graph-based; geographic coordinates, map tiles, and map routing are not required.

NON-NEGOTIABLE REQUIREMENTS
1. H.O., branches, and customers are graph nodes; pairwise distances are weighted edges.
2. Import Branch_branch_km.csv, Branch_customer_km.csv, and Customer_customer_km.csv. Parse headers dynamically; never hardcode matrix dimensions.
3. User can start at H.O. or any branch, select branches/customers/orders, and choose return-to-start or a selected final destination.
4. The route order must be calculated; never impose a fixed route sequence.
5. Support Bike, Loader Rickshaw, Pickup, and Truck.
6. Support automatic recommendation and manual vehicle selection.
7. Validate availability, maximum weight, and maximum volume. Order value is not physical weight and must not be the only vehicle-selection rule.
8. Fuel prices, averages, capacities, speeds, and operating costs must be configurable. Do not invent real values.
9. Balanced optimization considers normalized distance, estimated cost, and estimated time with editable weights summing to 1.
10. Implement Dijkstra and Held-Karp DP for manageable selected-stop counts. Floyd-Warshall is optional and only used when appropriate to the underlying graph. Clearly label heuristic results.
11. Save route, stop order, algorithm, weights, and assumptions in SQLite.
12. Use MVVM and separate Views, ViewModels, services, algorithms, and repositories.
13. Add validation, useful errors, asynchronous large imports/calculations, and unit tests.
14. Never fabricate location details or claim unknown distances are verified road distances.
15. Implement all ten screens in this README.

REQUIRED SCREENS
1 Dashboard
2 Location Management
3 Order Management
4 Vehicle Management
5 Fuel & Cost Settings
6 Graph & Distance Management
7 Route Planner
8 Optimization Results
9 Reports & History
10 Settings

DESIGN
Create a professional, consistent WPF desktop UI with left sidebar navigation, top bar, page titles, readable data grids, forms, validation messages, and responsive resizing. Buttons must work; do not leave fake/inert actions.

WORK IN PHASES — DO NOT SKIP

PHASE 1 — FOUNDATION
Inspect the existing workspace and installed .NET SDK. If a project already exists, review and preserve useful work. Create/organize the WPF solution, MVVM folders, app startup, navigation shell, theme, and placeholder views for all ten screens. Add only necessary packages. Build and report exact results. Stop for review.

PHASE 2 — DATABASE AND MASTER DATA
Design SQLite schema and initialization. Implement repositories and CRUD for locations, orders, and vehicles. Clearly label any demo data. Build and test. Stop for review.

PHASE 3 — CSV AND GRAPH
Implement CSV preview, dynamic parsing, validation, and transactional import. Import the three supplied files. Build graph storage and graph inspection/search. Report actual dimensions and validation warnings. Do not guess provenance or distance method. Build and test. Stop for review.

PHASE 4 — ALGORITHMS
Implement Dijkstra and unit tests. Implement Held-Karp with a configurable practical stop limit and tests. Add optional nearest-neighbour heuristic for larger selections and label it as heuristic. Document complexity. Build and test. Stop for review.

PHASE 5 — VEHICLE AND COST ENGINE
Implement capacity/availability checks, fuel and operating-cost calculations, estimated time, normalized balanced score, and automatic recommendation. Test against hand-calculated examples. Build and test. Stop for review.

PHASE 6 — ROUTE PLANNER AND RESULTS
Connect selection UI to graph and optimization services. Support flexible start, selected stops, return/final destination. Show route sequence, metrics, vehicle comparison, warnings, and save route. Build and test. Stop for review.

PHASE 7 — REPORTS AND SETTINGS
Implement history, filters, CSV/PDF export where supported, settings, and backup/restore. Build and test. Stop for review.

PHASE 8 — FINAL VERIFICATION
Run all tests, build Release, fix errors, verify every navigation item/action, and provide setup instructions, database location, CSV import instructions, limitations, and executable output location.

AFTER EVERY PHASE, REPORT
- Files created/changed.
- Features completed.
- Packages added and reasons.
- Commands executed.
- Actual build/test results.
- Known issues or decisions needing user input.
- Exact next phase.

Do not claim a feature is complete unless implemented and tested. If something is ambiguous, explain it and choose the safest minimal implementation without inventing data.

START NOW WITH PHASE 1 ONLY. Inspect the workspace first, implement the foundation, build it, report the actual results, and then wait for review. Do not start Phase 2 until Phase 1 is approved.
```

## Final implementation reminders

-   Supply the three actual CSV files to the coding agent at the import
    phase.
-   Verify the source, units, coverage, and calculation method of the
    distance data.
-   Enter real vehicle capacities, fuel averages, fuel rates, and speed
    assumptions through settings.
-   Keep the first release focused on one-vehicle route planning; treat
    multi-vehicle dispatch as a separate scope expansion.
