namespace PakistanRouteOptimization.Core.DataAccess;

/// <summary>
/// Creates the PakistanDistribution MS SQL Server database if missing and initializes
/// all normalized tables, primary/foreign keys, check constraints, and indexes.
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly DatabaseContext _context;

    public DatabaseInitializer(DatabaseContext context)
    {
        _context = context;
    }

    public void Initialize()
    {
        // 1. Ensure target MS SQL Server database exists
        using (var masterConn = _context.CreateOpenMasterConnection())
        using (var dbCmd = masterConn.CreateCommand())
        {
            dbCmd.CommandText = """
                IF DB_ID(@db) IS NULL
                BEGIN
                    DECLARE @sql NVARCHAR(500) = N'CREATE DATABASE [' + REPLACE(@db, N']', N']]') + N'];';
                    EXEC sp_executesql @sql;
                END;
                """;
            dbCmd.Parameters.AddWithValue("@db", _context.DatabaseName);
            dbCmd.ExecuteNonQuery();
        }

        // 2. Create tables, constraints, and indexes inside target database
        using var conn = _context.CreateOpenConnection();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;

        cmd.CommandText = """
            IF OBJECT_ID('dbo.DatasetMetadata', 'U') IS NULL
            CREATE TABLE dbo.DatasetMetadata (
                Meta_Key   NVARCHAR(100) NOT NULL PRIMARY KEY,
                Meta_Value NVARCHAR(MAX) NOT NULL
            );

            IF OBJECT_ID('dbo.Cities', 'U') IS NULL
            CREATE TABLE dbo.Cities (
                City_ID            NVARCHAR(32)  NOT NULL PRIMARY KEY,
                City_hub           NVARCHAR(100) NOT NULL UNIQUE,
                Original_Branches  INT NOT NULL DEFAULT 0 CHECK (Original_Branches >= 0),
                New_Branches       INT NOT NULL DEFAULT 0 CHECK (New_Branches >= 0),
                Total_Branches     INT NOT NULL DEFAULT 0 CHECK (Total_Branches >= 0),
                Original_Customers INT NOT NULL DEFAULT 0 CHECK (Original_Customers >= 0),
                New_Customers      INT NOT NULL DEFAULT 0 CHECK (New_Customers >= 0),
                Total_Customers    INT NOT NULL DEFAULT 0 CHECK (Total_Customers >= 0)
            );

            IF OBJECT_ID('dbo.Branches', 'U') IS NULL
            CREATE TABLE dbo.Branches (
                Branch_ID     NVARCHAR(32)  NOT NULL PRIMARY KEY,
                Branch_Name   NVARCHAR(250) NOT NULL,
                City_hub      NVARCHAR(100) NOT NULL,
                Latitude      FLOAT NULL,
                Longitude     FLOAT NULL,
                Source_URL    NVARCHAR(400) NULL,
                Record_Status NVARCHAR(200) NOT NULL,
                Is_Synthetic  INT NOT NULL DEFAULT 0 CHECK (Is_Synthetic IN (0, 1)),
                Branch_Status NVARCHAR(50) NOT NULL DEFAULT 'Active',
                CONSTRAINT FK_Branches_Cities FOREIGN KEY (City_hub) REFERENCES dbo.Cities(City_hub)
            );

            IF OBJECT_ID('dbo.Customers', 'U') IS NULL
            CREATE TABLE dbo.Customers (
                Customer_ID          NVARCHAR(32)  NOT NULL PRIMARY KEY,
                Customer_Name        NVARCHAR(250) NOT NULL,
                Assigned_branch      NVARCHAR(32)  NOT NULL,
                City_hub             NVARCHAR(100) NOT NULL,
                Market               NVARCHAR(200) NULL,
                Customer_Type        NVARCHAR(120) NULL,
                Latitude             FLOAT NULL,
                Longitude            FLOAT NULL,
                Assigned_distance_km FLOAT NULL CHECK (Assigned_distance_km IS NULL OR Assigned_distance_km >= 0),
                Record_Status        NVARCHAR(200) NOT NULL,
                Is_Synthetic         INT NOT NULL DEFAULT 0 CHECK (Is_Synthetic IN (0, 1)),
                Customer_Status      NVARCHAR(50) NOT NULL DEFAULT 'Active',
                CONSTRAINT FK_Customers_Branches FOREIGN KEY (Assigned_branch) REFERENCES dbo.Branches(Branch_ID),
                CONSTRAINT FK_Customers_Cities FOREIGN KEY (City_hub) REFERENCES dbo.Cities(City_hub)
            );

            IF OBJECT_ID('dbo.BranchDistances', 'U') IS NULL
            CREATE TABLE dbo.BranchDistances (
                Source_Branch_ID      NVARCHAR(32)  NOT NULL,
                Destination_Branch_ID NVARCHAR(32)  NOT NULL,
                Distance_KM           FLOAT NOT NULL CHECK (Distance_KM >= 0),
                Source_Dataset        NVARCHAR(200) NOT NULL,
                CONSTRAINT PK_BranchDistances PRIMARY KEY CLUSTERED (Source_Branch_ID, Destination_Branch_ID),
                CONSTRAINT FK_BB_Src FOREIGN KEY (Source_Branch_ID) REFERENCES dbo.Branches(Branch_ID),
                CONSTRAINT FK_BB_Dst FOREIGN KEY (Destination_Branch_ID) REFERENCES dbo.Branches(Branch_ID)
            );

            IF OBJECT_ID('dbo.BranchCustomerDistances', 'U') IS NULL
            CREATE TABLE dbo.BranchCustomerDistances (
                Branch_ID      NVARCHAR(32)  NOT NULL,
                Customer_ID    NVARCHAR(32)  NOT NULL,
                Distance_KM    FLOAT NOT NULL CHECK (Distance_KM >= 0),
                Source_Dataset NVARCHAR(200) NOT NULL,
                CONSTRAINT PK_BranchCustomerDistances PRIMARY KEY CLUSTERED (Branch_ID, Customer_ID),
                CONSTRAINT FK_BC_Branch FOREIGN KEY (Branch_ID) REFERENCES dbo.Branches(Branch_ID),
                CONSTRAINT FK_BC_Cust FOREIGN KEY (Customer_ID) REFERENCES dbo.Customers(Customer_ID)
            );

            IF OBJECT_ID('dbo.CustomerDistances', 'U') IS NULL
            CREATE TABLE dbo.CustomerDistances (
                Source_Customer_ID      NVARCHAR(32)  NOT NULL,
                Destination_Customer_ID NVARCHAR(32)  NOT NULL,
                Distance_KM             FLOAT NOT NULL CHECK (Distance_KM >= 0),
                Block_Name              NVARCHAR(120) NOT NULL,
                CONSTRAINT PK_CustomerDistances PRIMARY KEY CLUSTERED (Source_Customer_ID, Destination_Customer_ID),
                CONSTRAINT FK_CC_Src FOREIGN KEY (Source_Customer_ID) REFERENCES dbo.Customers(Customer_ID),
                CONSTRAINT FK_CC_Dst FOREIGN KEY (Destination_Customer_ID) REFERENCES dbo.Customers(Customer_ID)
            );

            IF OBJECT_ID('dbo.HeadOfficeProfile', 'U') IS NULL
            CREATE TABLE dbo.HeadOfficeProfile (
                HeadOffice_ID NVARCHAR(32)  NOT NULL PRIMARY KEY,
                Name          NVARCHAR(200) NOT NULL,
                City_hub      NVARCHAR(100) NULL,
                Latitude      FLOAT NULL,
                Longitude     FLOAT NULL,
                Is_Configured INT NOT NULL DEFAULT 0 CHECK (Is_Configured IN (0, 1)),
                Notes         NVARCHAR(MAX) NULL
            );

            IF OBJECT_ID('dbo.HeadOfficeConnections', 'U') IS NULL
            CREATE TABLE dbo.HeadOfficeConnections (
                HeadOffice_ID     NVARCHAR(32)  NOT NULL,
                Branch_ID         NVARCHAR(32)  NOT NULL,
                Distance_KM       FLOAT NOT NULL CHECK (Distance_KM >= 0),
                Connection_Status NVARCHAR(50)  NOT NULL DEFAULT 'Configured',
                Distance_Source   NVARCHAR(150) NOT NULL DEFAULT 'User Entry',
                Updated_At        NVARCHAR(64)  NOT NULL,
                CONSTRAINT PK_HeadOfficeConnections PRIMARY KEY CLUSTERED (HeadOffice_ID, Branch_ID),
                CONSTRAINT FK_HOC_Profile FOREIGN KEY (HeadOffice_ID) REFERENCES dbo.HeadOfficeProfile(HeadOffice_ID),
                CONSTRAINT FK_HOC_Branch FOREIGN KEY (Branch_ID) REFERENCES dbo.Branches(Branch_ID)
            );

            IF OBJECT_ID('dbo.Vehicles', 'U') IS NULL
            CREATE TABLE dbo.Vehicles (
                Vehicle_ID            NVARCHAR(32)  NOT NULL PRIMARY KEY,
                Vehicle_Name          NVARCHAR(150) NOT NULL,
                Vehicle_Type          NVARCHAR(60)  NOT NULL,
                Mileage_Km_Per_Litre  FLOAT NULL CHECK (Mileage_Km_Per_Litre IS NULL OR Mileage_Km_Per_Litre > 0),
                Fuel_Capacity_Litres  FLOAT NULL CHECK (Fuel_Capacity_Litres IS NULL OR Fuel_Capacity_Litres > 0),
                Max_Weight_Kg         FLOAT NULL CHECK (Max_Weight_Kg IS NULL OR Max_Weight_Kg > 0),
                Max_Volume_M3         FLOAT NULL CHECK (Max_Volume_M3 IS NULL OR Max_Volume_M3 > 0),
                Fuel_Type             NVARCHAR(50)  NULL,
                Availability_Status   NVARCHAR(50)  NOT NULL DEFAULT 'Available',
                Notes                 NVARCHAR(500) NULL
            );

            IF OBJECT_ID('dbo.SupplyAreas', 'U') IS NULL
            CREATE TABLE dbo.SupplyAreas (
                Area_ID       INT IDENTITY(1,1) PRIMARY KEY,
                City_hub      NVARCHAR(100) NOT NULL,
                Branch_ID     NVARCHAR(32)  NOT NULL,
                Market_Name   NVARCHAR(200) NOT NULL,
                Division_Type NVARCHAR(100) NOT NULL DEFAULT 'Intra-City',
                Notes         NVARCHAR(500) NULL,
                CONSTRAINT UQ_SupplyAreas UNIQUE (City_hub, Branch_ID, Market_Name),
                CONSTRAINT FK_SA_City FOREIGN KEY (City_hub) REFERENCES dbo.Cities(City_hub),
                CONSTRAINT FK_SA_Branch FOREIGN KEY (Branch_ID) REFERENCES dbo.Branches(Branch_ID)
            );

            IF OBJECT_ID('dbo.Bookings', 'U') IS NULL
            CREATE TABLE dbo.Bookings (
                Booking_ID         NVARCHAR(64)  NOT NULL PRIMARY KEY,
                Customer_ID        NVARCHAR(32)  NOT NULL,
                Assigned_Branch_ID NVARCHAR(32)  NOT NULL,
                Order_Details      NVARCHAR(500) NOT NULL,
                Weight_Kg          FLOAT NULL CHECK (Weight_Kg IS NULL OR Weight_Kg >= 0),
                Volume_M3          FLOAT NULL CHECK (Volume_M3 IS NULL OR Volume_M3 >= 0),
                Order_Value_PKR    FLOAT NULL CHECK (Order_Value_PKR IS NULL OR Order_Value_PKR >= 0),
                Priority           NVARCHAR(30)  NOT NULL DEFAULT 'Normal',
                Status             NVARCHAR(30)  NOT NULL DEFAULT 'Pending',
                Created_At         NVARCHAR(64)  NOT NULL,
                CONSTRAINT FK_Book_Cust FOREIGN KEY (Customer_ID) REFERENCES dbo.Customers(Customer_ID),
                CONSTRAINT FK_Book_Branch FOREIGN KEY (Assigned_Branch_ID) REFERENCES dbo.Branches(Branch_ID)
            );

            IF OBJECT_ID('dbo.DeliveryPlans', 'U') IS NULL
            CREATE TABLE dbo.DeliveryPlans (
                Plan_ID               NVARCHAR(64) NOT NULL PRIMARY KEY,
                Source_Branch_ID      NVARCHAR(32) NOT NULL,
                Vehicle_ID            NVARCHAR(32) NULL,
                Total_Estimated_KM    FLOAT NOT NULL DEFAULT 0,
                Configured_Mileage    FLOAT NULL,
                Estimated_Fuel_Litres FLOAT NULL,
                Status                NVARCHAR(40) NOT NULL DEFAULT 'Planned',
                Created_At            NVARCHAR(64) NOT NULL,
                CONSTRAINT FK_DP_Branch FOREIGN KEY (Source_Branch_ID) REFERENCES dbo.Branches(Branch_ID),
                CONSTRAINT FK_DP_Vehicle FOREIGN KEY (Vehicle_ID) REFERENCES dbo.Vehicles(Vehicle_ID)
            );

            IF OBJECT_ID('dbo.DeliveryPlanStops', 'U') IS NULL
            CREATE TABLE dbo.DeliveryPlanStops (
                Plan_ID         NVARCHAR(64) NOT NULL,
                Stop_Order      INT NOT NULL,
                Node_ID         NVARCHAR(32) NOT NULL,
                Node_Type       NVARCHAR(32) NOT NULL,
                Leg_Distance_KM FLOAT NOT NULL DEFAULT 0,
                Booking_ID      NVARCHAR(64) NULL,
                CONSTRAINT PK_DeliveryPlanStops PRIMARY KEY CLUSTERED (Plan_ID, Stop_Order),
                CONSTRAINT FK_DPS_Plan FOREIGN KEY (Plan_ID) REFERENCES dbo.DeliveryPlans(Plan_ID) ON DELETE CASCADE
            );

            IF OBJECT_ID('dbo.RouteExecutionHistory', 'U') IS NULL
            CREATE TABLE dbo.RouteExecutionHistory (
                Run_ID              NVARCHAR(64)  NOT NULL PRIMARY KEY,
                Graph_Mode          NVARCHAR(64)  NOT NULL,
                Algorithm_Name      NVARCHAR(120) NOT NULL,
                Source_Node_ID      NVARCHAR(32)  NOT NULL,
                Destination_Node_ID NVARCHAR(32)  NULL,
                Path_Sequence       NVARCHAR(MAX) NULL,
                Total_Distance_KM   FLOAT NULL,
                Vertex_Count        INT NOT NULL,
                Edge_Count          INT NOT NULL,
                Execution_Time_Ms   FLOAT NOT NULL,
                Executed_At         NVARCHAR(64) NOT NULL
            );

            IF OBJECT_ID('dbo.DataImportHistory', 'U') IS NULL
            CREATE TABLE dbo.DataImportHistory (
                Import_ID         INT IDENTITY(1,1) PRIMARY KEY,
                File_Name         NVARCHAR(200) NOT NULL,
                Total_Records     INT NOT NULL,
                Valid_Records     INT NOT NULL,
                Invalid_Records   INT NOT NULL,
                Duplicate_Records INT NOT NULL,
                Missing_Count     INT NOT NULL,
                Summary_Note      NVARCHAR(500) NULL,
                Imported_At       NVARCHAR(64) NOT NULL
            );

            IF OBJECT_ID('dbo.AppSettings', 'U') IS NULL
            CREATE TABLE dbo.AppSettings (
                Setting_Key   NVARCHAR(100) NOT NULL PRIMARY KEY,
                Setting_Value NVARCHAR(MAX) NOT NULL
            );

            -- Performance Indexes
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Branches_CityHub' AND object_id = OBJECT_ID('dbo.Branches'))
                CREATE INDEX IX_Branches_CityHub ON dbo.Branches(City_hub);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_CityHub' AND object_id = OBJECT_ID('dbo.Customers'))
                CREATE INDEX IX_Customers_CityHub ON dbo.Customers(City_hub);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customers_AssignedBranch' AND object_id = OBJECT_ID('dbo.Customers'))
                CREATE INDEX IX_Customers_AssignedBranch ON dbo.Customers(Assigned_branch);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BranchDistances_Dest' AND object_id = OBJECT_ID('dbo.BranchDistances'))
                CREATE INDEX IX_BranchDistances_Dest ON dbo.BranchDistances(Destination_Branch_ID);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_BranchCustomerDistances_Cust' AND object_id = OBJECT_ID('dbo.BranchCustomerDistances'))
                CREATE INDEX IX_BranchCustomerDistances_Cust ON dbo.BranchCustomerDistances(Customer_ID);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CustomerDistances_Dest' AND object_id = OBJECT_ID('dbo.CustomerDistances'))
                CREATE INDEX IX_CustomerDistances_Dest ON dbo.CustomerDistances(Destination_Customer_ID);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Bookings_Customer' AND object_id = OBJECT_ID('dbo.Bookings'))
                CREATE INDEX IX_Bookings_Customer ON dbo.Bookings(Customer_ID);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Bookings_Branch' AND object_id = OBJECT_ID('dbo.Bookings'))
                CREATE INDEX IX_Bookings_Branch ON dbo.Bookings(Assigned_Branch_ID);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RouteHistory_Time' AND object_id = OBJECT_ID('dbo.RouteExecutionHistory'))
                CREATE INDEX IX_RouteHistory_Time ON dbo.RouteExecutionHistory(Executed_At DESC);

            -- Default unconfigured Head Office row (never invent H.O. city, coordinates, or branch distances)
            IF NOT EXISTS (SELECT 1 FROM dbo.HeadOfficeProfile WHERE HeadOffice_ID = 'HO-001')
                INSERT INTO dbo.HeadOfficeProfile (HeadOffice_ID, Name, City_hub, Latitude, Longitude, Is_Configured, Notes)
                VALUES ('HO-001', 'Head Office (Unconfigured)', '', NULL, NULL, 0,
                        'No Head Office distances exist in the source dataset. Configure H.O. details and branch distances explicitly.');
            """;

        cmd.ExecuteNonQuery();
        tx.Commit();
    }
}
