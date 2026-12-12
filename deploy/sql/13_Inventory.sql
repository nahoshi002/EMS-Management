IF OBJECT_ID(N'[Inventory].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Inventory') IS NULL EXEC(N'CREATE SCHEMA [Inventory];');
    CREATE TABLE [Inventory].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Inventory') IS NULL EXEC(N'CREATE SCHEMA [Inventory];');
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Item] (
        [Item_ID] uniqueidentifier NOT NULL,
        [Item_Code] nvarchar(30) NOT NULL,
        [Item_Name] nvarchar(200) NOT NULL,
        [Item_Base_Unit] nvarchar(30) NOT NULL,
        [Item_Tracking_Type] nvarchar(30) NOT NULL,
        [Item_Status] nvarchar(30) NOT NULL,
        [Item_Created_At] datetimeoffset NOT NULL,
        [Item_Created_By_User_ID] uniqueidentifier NULL,
        [Item_Updated_At] datetimeoffset NULL,
        [Item_Updated_By_User_ID] uniqueidentifier NULL,
        [Item_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Item] PRIMARY KEY ([Item_ID]),
        CONSTRAINT [AK_Item_Company_ID_Item_ID] UNIQUE ([Company_ID], [Item_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Warehouse] (
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Warehouse_Code] nvarchar(30) NOT NULL,
        [Warehouse_Name] nvarchar(200) NOT NULL,
        [Warehouse_Status] nvarchar(30) NOT NULL,
        [Warehouse_Created_At] datetimeoffset NOT NULL,
        [Warehouse_Created_By_User_ID] uniqueidentifier NULL,
        [Warehouse_Updated_At] datetimeoffset NULL,
        [Warehouse_Updated_By_User_ID] uniqueidentifier NULL,
        [Warehouse_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Warehouse] PRIMARY KEY ([Warehouse_ID]),
        CONSTRAINT [AK_Warehouse_Company_ID_Warehouse_ID] UNIQUE ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Item_Unit_Conversion] (
        [Item_Unit_Conversion_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Item_Unit_Conversion_Unit] nvarchar(30) NOT NULL,
        [Item_Unit_Conversion_Factor] decimal(18,6) NOT NULL,
        [Item_Unit_Conversion_Effective_From] date NOT NULL,
        [Item_Unit_Conversion_Effective_To] date NULL,
        [Item_Unit_Conversion_Created_At] datetimeoffset NOT NULL,
        [Item_Unit_Conversion_Created_By_User_ID] uniqueidentifier NULL,
        [Item_Unit_Conversion_Updated_At] datetimeoffset NULL,
        [Item_Unit_Conversion_Updated_By_User_ID] uniqueidentifier NULL,
        [Item_Unit_Conversion_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Item_Unit_Conversion] PRIMARY KEY ([Item_Unit_Conversion_ID]),
        CONSTRAINT [FK_Item_Unit_Conversion_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Lot] (
        [Stock_Lot_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Stock_Lot_Number] nvarchar(100) NOT NULL,
        [Stock_Lot_Expiry_Date] date NULL,
        [Stock_Lot_Quality_Status] nvarchar(30) NOT NULL,
        [Stock_Lot_Created_At] datetimeoffset NOT NULL,
        [Stock_Lot_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Lot_Updated_At] datetimeoffset NULL,
        [Stock_Lot_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Lot_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Lot] PRIMARY KEY ([Stock_Lot_ID]),
        CONSTRAINT [AK_Stock_Lot_Company_ID_Stock_Lot_ID] UNIQUE ([Company_ID], [Stock_Lot_ID]),
        CONSTRAINT [FK_Stock_Lot_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Item_Warehouse_Setting] (
        [Item_Warehouse_Setting_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Item_Warehouse_Setting_Min_Quantity] decimal(18,4) NULL,
        [Item_Warehouse_Setting_Near_Expiry_Days] int NULL,
        [Item_Warehouse_Setting_Slow_Moving_Days] int NULL,
        [Item_Warehouse_Setting_Created_At] datetimeoffset NOT NULL,
        [Item_Warehouse_Setting_Created_By_User_ID] uniqueidentifier NULL,
        [Item_Warehouse_Setting_Updated_At] datetimeoffset NULL,
        [Item_Warehouse_Setting_Updated_By_User_ID] uniqueidentifier NULL,
        [Item_Warehouse_Setting_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Item_Warehouse_Setting] PRIMARY KEY ([Item_Warehouse_Setting_ID]),
        CONSTRAINT [FK_Item_Warehouse_Setting_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID]),
        CONSTRAINT [FK_Item_Warehouse_Setting_Warehouse_Company_ID_Warehouse_ID] FOREIGN KEY ([Company_ID], [Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Count] (
        [Stock_Count_ID] uniqueidentifier NOT NULL,
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Stock_Count_Number] nvarchar(50) NOT NULL,
        [Stock_Count_Count_Date] date NOT NULL,
        [Stock_Count_Status] nvarchar(30) NOT NULL,
        [Result_Document_ID] uniqueidentifier NULL,
        [Stock_Count_Created_At] datetimeoffset NOT NULL,
        [Stock_Count_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Updated_At] datetimeoffset NULL,
        [Stock_Count_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Count] PRIMARY KEY ([Stock_Count_ID]),
        CONSTRAINT [AK_Stock_Count_Company_ID_Stock_Count_ID] UNIQUE ([Company_ID], [Stock_Count_ID]),
        CONSTRAINT [FK_Stock_Count_Warehouse_Company_ID_Warehouse_ID] FOREIGN KEY ([Company_ID], [Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Movement] (
        [Stock_Movement_ID] uniqueidentifier NOT NULL,
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Destination_Warehouse_ID] uniqueidentifier NULL,
        [Stock_Movement_Type] nvarchar(30) NOT NULL,
        [Stock_Movement_Number] nvarchar(50) NOT NULL,
        [Stock_Movement_Occurred_At] datetimeoffset NOT NULL,
        [Stock_Movement_Status] nvarchar(30) NOT NULL,
        [Stock_Movement_Created_At] datetimeoffset NOT NULL,
        [Stock_Movement_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Movement_Updated_At] datetimeoffset NULL,
        [Stock_Movement_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Movement_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Movement] PRIMARY KEY ([Stock_Movement_ID]),
        CONSTRAINT [AK_Stock_Movement_Company_ID_Stock_Movement_ID] UNIQUE ([Company_ID], [Stock_Movement_ID]),
        CONSTRAINT [FK_Stock_Movement_Warehouse_Company_ID_Destination_Warehouse_ID] FOREIGN KEY ([Company_ID], [Destination_Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID]),
        CONSTRAINT [FK_Stock_Movement_Warehouse_Company_ID_Warehouse_ID] FOREIGN KEY ([Company_ID], [Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Balance] (
        [Stock_Balance_ID] uniqueidentifier NOT NULL,
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Stock_Lot_ID] uniqueidentifier NULL,
        [Stock_Balance_Physical_Quantity] decimal(18,4) NOT NULL,
        [Stock_Balance_Reserved_Quantity] decimal(18,4) NOT NULL,
        [Stock_Balance_Created_At] datetimeoffset NOT NULL,
        [Stock_Balance_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Balance_Updated_At] datetimeoffset NULL,
        [Stock_Balance_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Balance_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Balance] PRIMARY KEY ([Stock_Balance_ID]),
        CONSTRAINT [FK_Stock_Balance_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID]),
        CONSTRAINT [FK_Stock_Balance_Stock_Lot_Company_ID_Stock_Lot_ID] FOREIGN KEY ([Company_ID], [Stock_Lot_ID]) REFERENCES [Inventory].[Stock_Lot] ([Company_ID], [Stock_Lot_ID]),
        CONSTRAINT [FK_Stock_Balance_Warehouse_Company_ID_Warehouse_ID] FOREIGN KEY ([Company_ID], [Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Reservation] (
        [Stock_Reservation_ID] uniqueidentifier NOT NULL,
        [Warehouse_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Stock_Lot_ID] uniqueidentifier NULL,
        [Stock_Reservation_Quantity] decimal(18,4) NOT NULL,
        [Stock_Reservation_Source_Type] nvarchar(80) NOT NULL,
        [Stock_Reservation_Source_ID] uniqueidentifier NOT NULL,
        [Stock_Reservation_Status] nvarchar(30) NOT NULL,
        [Stock_Reservation_Created_At] datetimeoffset NOT NULL,
        [Stock_Reservation_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Reservation_Updated_At] datetimeoffset NULL,
        [Stock_Reservation_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Reservation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Reservation] PRIMARY KEY ([Stock_Reservation_ID]),
        CONSTRAINT [FK_Stock_Reservation_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID]),
        CONSTRAINT [FK_Stock_Reservation_Stock_Lot_Company_ID_Stock_Lot_ID] FOREIGN KEY ([Company_ID], [Stock_Lot_ID]) REFERENCES [Inventory].[Stock_Lot] ([Company_ID], [Stock_Lot_ID]),
        CONSTRAINT [FK_Stock_Reservation_Warehouse_Company_ID_Warehouse_ID] FOREIGN KEY ([Company_ID], [Warehouse_ID]) REFERENCES [Inventory].[Warehouse] ([Company_ID], [Warehouse_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Count_Line] (
        [Stock_Count_Line_ID] uniqueidentifier NOT NULL,
        [Stock_Count_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Stock_Lot_ID] uniqueidentifier NULL,
        [Stock_Count_Line_System_Quantity] decimal(18,4) NOT NULL,
        [Stock_Count_Line_Counted_Quantity] decimal(18,4) NULL,
        [Stock_Count_Line_Reason] nvarchar(500) NULL,
        [Stock_Count_Line_Created_At] datetimeoffset NOT NULL,
        [Stock_Count_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Line_Updated_At] datetimeoffset NULL,
        [Stock_Count_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Count_Line] PRIMARY KEY ([Stock_Count_Line_ID]),
        CONSTRAINT [FK_Stock_Count_Line_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID]),
        CONSTRAINT [FK_Stock_Count_Line_Stock_Count_Company_ID_Stock_Count_ID] FOREIGN KEY ([Company_ID], [Stock_Count_ID]) REFERENCES [Inventory].[Stock_Count] ([Company_ID], [Stock_Count_ID]),
        CONSTRAINT [FK_Stock_Count_Line_Stock_Lot_Company_ID_Stock_Lot_ID] FOREIGN KEY ([Company_ID], [Stock_Lot_ID]) REFERENCES [Inventory].[Stock_Lot] ([Company_ID], [Stock_Lot_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Movement_Line] (
        [Stock_Movement_Line_ID] uniqueidentifier NOT NULL,
        [Stock_Movement_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NOT NULL,
        [Stock_Lot_ID] uniqueidentifier NULL,
        [Stock_Movement_Line_Quantity] decimal(18,4) NOT NULL,
        [Stock_Movement_Line_Unit_Price] decimal(19,4) NULL,
        [Stock_Movement_Line_Source_Line_ID] uniqueidentifier NULL,
        [Stock_Movement_Line_Created_At] datetimeoffset NOT NULL,
        [Stock_Movement_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Movement_Line_Updated_At] datetimeoffset NULL,
        [Stock_Movement_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Movement_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Movement_Line] PRIMARY KEY ([Stock_Movement_Line_ID]),
        CONSTRAINT [FK_Stock_Movement_Line_Item_Company_ID_Item_ID] FOREIGN KEY ([Company_ID], [Item_ID]) REFERENCES [Inventory].[Item] ([Company_ID], [Item_ID]),
        CONSTRAINT [FK_Stock_Movement_Line_Stock_Lot_Company_ID_Stock_Lot_ID] FOREIGN KEY ([Company_ID], [Stock_Lot_ID]) REFERENCES [Inventory].[Stock_Lot] ([Company_ID], [Stock_Lot_ID]),
        CONSTRAINT [FK_Stock_Movement_Line_Stock_Movement_Company_ID_Stock_Movement_ID] FOREIGN KEY ([Company_ID], [Stock_Movement_ID]) REFERENCES [Inventory].[Stock_Movement] ([Company_ID], [Stock_Movement_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Item_Company_ID_Item_Code] ON [Inventory].[Item] ([Company_ID], [Item_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Item_Unit_Conversion_Company_ID_Item_ID] ON [Inventory].[Item_Unit_Conversion] ([Company_ID], [Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Item_Warehouse_Setting_Company_ID_Item_ID_Warehouse_ID] ON [Inventory].[Item_Warehouse_Setting] ([Company_ID], [Item_ID], [Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Item_Warehouse_Setting_Company_ID_Warehouse_ID] ON [Inventory].[Item_Warehouse_Setting] ([Company_ID], [Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Balance_Company_ID_Item_ID] ON [Inventory].[Stock_Balance] ([Company_ID], [Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Balance_Company_ID_Stock_Lot_ID] ON [Inventory].[Stock_Balance] ([Company_ID], [Stock_Lot_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Stock_Balance_Company_ID_Warehouse_ID_Item_ID_Stock_Lot_ID] ON [Inventory].[Stock_Balance] ([Company_ID], [Warehouse_ID], [Item_ID], [Stock_Lot_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Stock_Count_Company_ID_Stock_Count_Number] ON [Inventory].[Stock_Count] ([Company_ID], [Stock_Count_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Company_ID_Warehouse_ID] ON [Inventory].[Stock_Count] ([Company_ID], [Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Result_Document_ID] ON [Inventory].[Stock_Count] ([Result_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Line_Company_ID_Item_ID] ON [Inventory].[Stock_Count_Line] ([Company_ID], [Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Line_Company_ID_Stock_Count_ID] ON [Inventory].[Stock_Count_Line] ([Company_ID], [Stock_Count_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Line_Company_ID_Stock_Lot_ID] ON [Inventory].[Stock_Count_Line] ([Company_ID], [Stock_Lot_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Stock_Lot_Company_ID_Item_ID_Stock_Lot_Number] ON [Inventory].[Stock_Lot] ([Company_ID], [Item_ID], [Stock_Lot_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Company_ID_Destination_Warehouse_ID] ON [Inventory].[Stock_Movement] ([Company_ID], [Destination_Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Stock_Movement_Company_ID_Stock_Movement_Number] ON [Inventory].[Stock_Movement] ([Company_ID], [Stock_Movement_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Company_ID_Warehouse_ID] ON [Inventory].[Stock_Movement] ([Company_ID], [Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Line_Company_ID_Item_ID] ON [Inventory].[Stock_Movement_Line] ([Company_ID], [Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Line_Company_ID_Stock_Lot_ID] ON [Inventory].[Stock_Movement_Line] ([Company_ID], [Stock_Lot_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Line_Company_ID_Stock_Movement_ID] ON [Inventory].[Stock_Movement_Line] ([Company_ID], [Stock_Movement_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Movement_Line_Stock_Movement_Line_Source_Line_ID] ON [Inventory].[Stock_Movement_Line] ([Stock_Movement_Line_Source_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Reservation_Company_ID_Item_ID] ON [Inventory].[Stock_Reservation] ([Company_ID], [Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Reservation_Company_ID_Stock_Lot_ID] ON [Inventory].[Stock_Reservation] ([Company_ID], [Stock_Lot_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Reservation_Company_ID_Warehouse_ID] ON [Inventory].[Stock_Reservation] ([Company_ID], [Warehouse_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Stock_Reservation_Stock_Reservation_Source_Type_Stock_Reservation_Source_ID] ON [Inventory].[Stock_Reservation] ([Stock_Reservation_Source_Type], [Stock_Reservation_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Warehouse_Company_ID_Warehouse_Code] ON [Inventory].[Warehouse] ([Company_ID], [Warehouse_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Warehouse_Department_ID] ON [Inventory].[Warehouse] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111181846_InitialCreate'
)
BEGIN
    INSERT INTO [Inventory].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111181846_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061209_StockCountPostingFailure'
)
BEGIN
    CREATE TABLE [Inventory].[Stock_Count_Posting_Error] (
        [Stock_Count_Posting_Error_ID] uniqueidentifier NOT NULL,
        [Stock_Count_ID] uniqueidentifier NOT NULL,
        [Stock_Count_Posting_Error_Code] nvarchar(100) NOT NULL,
        [Stock_Count_Posting_Error_Message] nvarchar(1000) NOT NULL,
        [Stock_Count_Posting_Error_Created_At] datetimeoffset NOT NULL,
        [Stock_Count_Posting_Error_Created_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Posting_Error_Updated_At] datetimeoffset NULL,
        [Stock_Count_Posting_Error_Updated_By_User_ID] uniqueidentifier NULL,
        [Stock_Count_Posting_Error_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Stock_Count_Posting_Error] PRIMARY KEY ([Stock_Count_Posting_Error_ID]),
        CONSTRAINT [FK_Stock_Count_Posting_Error_Stock_Count_Company_ID_Stock_Count_ID] FOREIGN KEY ([Company_ID], [Stock_Count_ID]) REFERENCES [Inventory].[Stock_Count] ([Company_ID], [Stock_Count_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061209_StockCountPostingFailure'
)
BEGIN
    CREATE INDEX [IX_Stock_Count_Posting_Error_Company_ID_Stock_Count_ID] ON [Inventory].[Stock_Count_Posting_Error] ([Company_ID], [Stock_Count_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Inventory].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061209_StockCountPostingFailure'
)
BEGIN
    INSERT INTO [Inventory].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212061209_StockCountPostingFailure', N'10.0.15');
END;

COMMIT;
GO

