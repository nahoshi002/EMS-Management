IF OBJECT_ID(N'[Finance].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Finance') IS NULL EXEC(N'CREATE SCHEMA [Finance];');
    CREATE TABLE [Finance].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Finance') IS NULL EXEC(N'CREATE SCHEMA [Finance];');
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Budget] (
        [Budget_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NULL,
        [Project_ID] uniqueidentifier NULL,
        [Budget_Code] nvarchar(30) NOT NULL,
        [Budget_Version_Number] int NOT NULL,
        [Budget_Start_Date] date NOT NULL,
        [Budget_End_Date] date NOT NULL,
        [Budget_Currency_Code] char(3) NOT NULL,
        [Budget_Status] nvarchar(30) NOT NULL,
        [Budget_Created_At] datetimeoffset NOT NULL,
        [Budget_Created_By_User_ID] uniqueidentifier NULL,
        [Budget_Updated_At] datetimeoffset NULL,
        [Budget_Updated_By_User_ID] uniqueidentifier NULL,
        [Budget_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Budget] PRIMARY KEY ([Budget_ID]),
        CONSTRAINT [AK_Budget_Company_ID_Budget_ID] UNIQUE ([Company_ID], [Budget_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Debt] (
        [Debt_ID] uniqueidentifier NOT NULL,
        [Partner_ID] uniqueidentifier NOT NULL,
        [Debt_Source_Type] nvarchar(80) NOT NULL,
        [Debt_Source_ID] uniqueidentifier NOT NULL,
        [Debt_Type] nvarchar(20) NOT NULL,
        [Debt_Amount] decimal(19,4) NOT NULL,
        [Debt_Currency_Code] char(3) NOT NULL,
        [Debt_Due_Date] date NOT NULL,
        [Debt_Status] nvarchar(30) NOT NULL,
        [Debt_Created_At] datetimeoffset NOT NULL,
        [Debt_Created_By_User_ID] uniqueidentifier NULL,
        [Debt_Updated_At] datetimeoffset NULL,
        [Debt_Updated_By_User_ID] uniqueidentifier NULL,
        [Debt_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Debt] PRIMARY KEY ([Debt_ID]),
        CONSTRAINT [AK_Debt_Company_ID_Debt_ID] UNIQUE ([Company_ID], [Debt_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Finance_Request] (
        [Finance_Request_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Partner_ID] uniqueidentifier NULL,
        [Finance_Request_Type] nvarchar(50) NOT NULL,
        [Finance_Request_Amount] decimal(19,4) NOT NULL,
        [Finance_Request_Currency_Code] char(3) NOT NULL,
        [Finance_Request_Due_Date] date NULL,
        [Finance_Request_Status] nvarchar(30) NOT NULL,
        [Finance_Request_Created_At] datetimeoffset NOT NULL,
        [Finance_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Finance_Request_Updated_At] datetimeoffset NULL,
        [Finance_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Finance_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Finance_Request] PRIMARY KEY ([Finance_Request_ID]),
        CONSTRAINT [AK_Finance_Request_Company_ID_Finance_Request_ID] UNIQUE ([Company_ID], [Finance_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Budget_Line] (
        [Budget_Line_ID] uniqueidentifier NOT NULL,
        [Budget_ID] uniqueidentifier NOT NULL,
        [Budget_Line_Category_Code] nvarchar(50) NOT NULL,
        [Budget_Line_Approved_Amount] decimal(19,4) NOT NULL,
        [Budget_Line_Adjustment_Amount] decimal(19,4) NOT NULL,
        [Budget_Line_Created_At] datetimeoffset NOT NULL,
        [Budget_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Budget_Line_Updated_At] datetimeoffset NULL,
        [Budget_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Budget_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Budget_Line] PRIMARY KEY ([Budget_Line_ID]),
        CONSTRAINT [AK_Budget_Line_Company_ID_Budget_Line_ID] UNIQUE ([Company_ID], [Budget_Line_ID]),
        CONSTRAINT [FK_Budget_Line_Budget_Company_ID_Budget_ID] FOREIGN KEY ([Company_ID], [Budget_ID]) REFERENCES [Finance].[Budget] ([Company_ID], [Budget_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Payment] (
        [Payment_ID] uniqueidentifier NOT NULL,
        [Finance_Request_ID] uniqueidentifier NULL,
        [Partner_ID] uniqueidentifier NULL,
        [Payment_Reference] nvarchar(100) NOT NULL,
        [Payment_Amount] decimal(19,4) NOT NULL,
        [Payment_Currency_Code] char(3) NOT NULL,
        [Payment_Occurred_At] datetimeoffset NOT NULL,
        [Payment_Status] nvarchar(30) NOT NULL,
        [Payment_Created_At] datetimeoffset NOT NULL,
        [Payment_Created_By_User_ID] uniqueidentifier NULL,
        [Payment_Updated_At] datetimeoffset NULL,
        [Payment_Updated_By_User_ID] uniqueidentifier NULL,
        [Payment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payment] PRIMARY KEY ([Payment_ID]),
        CONSTRAINT [AK_Payment_Company_ID_Payment_ID] UNIQUE ([Company_ID], [Payment_ID]),
        CONSTRAINT [FK_Payment_Finance_Request_Company_ID_Finance_Request_ID] FOREIGN KEY ([Company_ID], [Finance_Request_ID]) REFERENCES [Finance].[Finance_Request] ([Company_ID], [Finance_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Budget_Reservation] (
        [Budget_Reservation_ID] uniqueidentifier NOT NULL,
        [Budget_Line_ID] uniqueidentifier NOT NULL,
        [Budget_Reservation_Source_Type] nvarchar(80) NOT NULL,
        [Budget_Reservation_Source_ID] uniqueidentifier NOT NULL,
        [Budget_Reservation_Amount] decimal(19,4) NOT NULL,
        [Budget_Reservation_Released_Amount] decimal(19,4) NOT NULL,
        [Budget_Reservation_Status] nvarchar(30) NOT NULL,
        [Budget_Reservation_Created_At] datetimeoffset NOT NULL,
        [Budget_Reservation_Created_By_User_ID] uniqueidentifier NULL,
        [Budget_Reservation_Updated_At] datetimeoffset NULL,
        [Budget_Reservation_Updated_By_User_ID] uniqueidentifier NULL,
        [Budget_Reservation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Budget_Reservation] PRIMARY KEY ([Budget_Reservation_ID]),
        CONSTRAINT [FK_Budget_Reservation_Budget_Line_Company_ID_Budget_Line_ID] FOREIGN KEY ([Company_ID], [Budget_Line_ID]) REFERENCES [Finance].[Budget_Line] ([Company_ID], [Budget_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE TABLE [Finance].[Debt_Settlement] (
        [Debt_Settlement_ID] uniqueidentifier NOT NULL,
        [Debt_ID] uniqueidentifier NOT NULL,
        [Payment_ID] uniqueidentifier NOT NULL,
        [Debt_Settlement_Amount] decimal(19,4) NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Debt_Settlement_Created_At] datetimeoffset NOT NULL,
        [Debt_Settlement_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Debt_Settlement] PRIMARY KEY ([Debt_Settlement_ID]),
        CONSTRAINT [FK_Debt_Settlement_Debt_Company_ID_Debt_ID] FOREIGN KEY ([Company_ID], [Debt_ID]) REFERENCES [Finance].[Debt] ([Company_ID], [Debt_ID]),
        CONSTRAINT [FK_Debt_Settlement_Payment_Company_ID_Payment_ID] FOREIGN KEY ([Company_ID], [Payment_ID]) REFERENCES [Finance].[Payment] ([Company_ID], [Payment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Budget_Company_ID_Budget_Code_Budget_Version_Number] ON [Finance].[Budget] ([Company_ID], [Budget_Code], [Budget_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Budget_Department_ID] ON [Finance].[Budget] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Budget_Project_ID] ON [Finance].[Budget] ([Project_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Budget_Line_Company_ID_Budget_ID_Budget_Line_Category_Code] ON [Finance].[Budget_Line] ([Company_ID], [Budget_ID], [Budget_Line_Category_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Budget_Reservation_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID] ON [Finance].[Budget_Reservation] ([Budget_Reservation_Source_Type], [Budget_Reservation_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Budget_Reservation_Company_ID_Budget_Line_ID] ON [Finance].[Budget_Reservation] ([Company_ID], [Budget_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID] ON [Finance].[Budget_Reservation] ([Company_ID], [Budget_Reservation_Source_Type], [Budget_Reservation_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Debt_Company_ID_Debt_Source_Type_Debt_Source_ID] ON [Finance].[Debt] ([Company_ID], [Debt_Source_Type], [Debt_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Debt_Debt_Source_Type_Debt_Source_ID] ON [Finance].[Debt] ([Debt_Source_Type], [Debt_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Debt_Partner_ID] ON [Finance].[Debt] ([Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Debt_Settlement_Company_ID_Debt_ID] ON [Finance].[Debt_Settlement] ([Company_ID], [Debt_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Debt_Settlement_Company_ID_Payment_ID] ON [Finance].[Debt_Settlement] ([Company_ID], [Payment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Finance_Request_Employee_ID] ON [Finance].[Finance_Request] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Finance_Request_Partner_ID] ON [Finance].[Finance_Request] ([Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payment_Company_ID_Finance_Request_ID] ON [Finance].[Payment] ([Company_ID], [Finance_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payment_Company_ID_Payment_Reference] ON [Finance].[Payment] ([Company_ID], [Payment_Reference]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payment_Partner_ID] ON [Finance].[Payment] ([Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134716_InitialCreate'
)
BEGIN
    INSERT INTO [Finance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111134716_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150418_PurchaseCommitments'
)
BEGIN
    DROP INDEX [IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID] ON [Finance].[Budget_Reservation];
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150418_PurchaseCommitments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID_Budget_Line_ID] ON [Finance].[Budget_Reservation] ([Company_ID], [Budget_Reservation_Source_Type], [Budget_Reservation_Source_ID], [Budget_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Finance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150418_PurchaseCommitments'
)
BEGIN
    INSERT INTO [Finance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111150418_PurchaseCommitments', N'10.0.14');
END;

COMMIT;
GO

