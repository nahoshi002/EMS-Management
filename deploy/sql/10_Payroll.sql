IF OBJECT_ID(N'[Payroll].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Payroll') IS NULL EXEC(N'CREATE SCHEMA [Payroll];');
    CREATE TABLE [Payroll].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Payroll') IS NULL EXEC(N'CREATE SCHEMA [Payroll];');
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Salary_Policy] (
        [Salary_Policy_ID] uniqueidentifier NOT NULL,
        [Salary_Policy_Code] nvarchar(30) NOT NULL,
        [Salary_Policy_Version_Number] int NOT NULL,
        [Salary_Policy_Effective_From] date NOT NULL,
        [Salary_Policy_Effective_To] date NULL,
        [Salary_Policy_Formula_Definition] nvarchar(max) NOT NULL,
        [Salary_Policy_Status] nvarchar(30) NOT NULL,
        [Salary_Policy_Created_At] datetimeoffset NOT NULL,
        [Salary_Policy_Created_By_User_ID] uniqueidentifier NULL,
        [Salary_Policy_Updated_At] datetimeoffset NULL,
        [Salary_Policy_Updated_By_User_ID] uniqueidentifier NULL,
        [Salary_Policy_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Salary_Policy] PRIMARY KEY ([Salary_Policy_ID]),
        CONSTRAINT [AK_Salary_Policy_Company_ID_Salary_Policy_ID] UNIQUE ([Company_ID], [Salary_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Period] (
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Attendance_Period_ID] uniqueidentifier NOT NULL,
        [Salary_Policy_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_Code] nvarchar(30) NOT NULL,
        [Payroll_Period_Version_Number] int NOT NULL,
        [Payroll_Period_Status] nvarchar(30) NOT NULL,
        [Payroll_Period_Created_At] datetimeoffset NOT NULL,
        [Payroll_Period_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Period_Updated_At] datetimeoffset NULL,
        [Payroll_Period_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Period_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Period] PRIMARY KEY ([Payroll_Period_ID]),
        CONSTRAINT [AK_Payroll_Period_Company_ID_Payroll_Period_ID] UNIQUE ([Company_ID], [Payroll_Period_ID]),
        CONSTRAINT [FK_Payroll_Period_Salary_Policy_Company_ID_Salary_Policy_ID] FOREIGN KEY ([Company_ID], [Salary_Policy_ID]) REFERENCES [Payroll].[Salary_Policy] ([Company_ID], [Salary_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payment_Batch] (
        [Payment_Batch_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_Number] nvarchar(50) NOT NULL,
        [Payment_Batch_Status] nvarchar(30) NOT NULL,
        [Payment_Batch_Reconciled_At] datetimeoffset NULL,
        [Payment_Batch_Created_At] datetimeoffset NOT NULL,
        [Payment_Batch_Created_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Updated_At] datetimeoffset NULL,
        [Payment_Batch_Updated_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payment_Batch] PRIMARY KEY ([Payment_Batch_ID]),
        CONSTRAINT [FK_Payment_Batch_Payroll_Period_Company_ID_Payroll_Period_ID] FOREIGN KEY ([Company_ID], [Payroll_Period_ID]) REFERENCES [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Line] (
        [Payroll_Line_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Payroll_Line_Gross_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Deduction_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Net_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Input_Snapshot] nvarchar(max) NOT NULL,
        [Payroll_Line_Created_At] datetimeoffset NOT NULL,
        [Payroll_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Line_Updated_At] datetimeoffset NULL,
        [Payroll_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Line] PRIMARY KEY ([Payroll_Line_ID]),
        CONSTRAINT [AK_Payroll_Line_Company_ID_Payroll_Line_ID] UNIQUE ([Company_ID], [Payroll_Line_ID]),
        CONSTRAINT [FK_Payroll_Line_Payroll_Period_Company_ID_Payroll_Period_ID] FOREIGN KEY ([Company_ID], [Payroll_Period_ID]) REFERENCES [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Adjustment] (
        [Payroll_Adjustment_ID] uniqueidentifier NOT NULL,
        [Payroll_Line_ID] uniqueidentifier NOT NULL,
        [Payroll_Adjustment_Amount] decimal(19,4) NOT NULL,
        [Payroll_Adjustment_Reason] nvarchar(1000) NOT NULL,
        [Payroll_Adjustment_Status] nvarchar(30) NOT NULL,
        [Payroll_Adjustment_Created_At] datetimeoffset NOT NULL,
        [Payroll_Adjustment_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Adjustment_Updated_At] datetimeoffset NULL,
        [Payroll_Adjustment_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Adjustment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Adjustment] PRIMARY KEY ([Payroll_Adjustment_ID]),
        CONSTRAINT [FK_Payroll_Adjustment_Payroll_Line_Company_ID_Payroll_Line_ID] FOREIGN KEY ([Company_ID], [Payroll_Line_ID]) REFERENCES [Payroll].[Payroll_Line] ([Company_ID], [Payroll_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payment_Batch_Company_ID_Payment_Batch_Number] ON [Payroll].[Payment_Batch] ([Company_ID], [Payment_Batch_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_Company_ID_Payroll_Period_ID] ON [Payroll].[Payment_Batch] ([Company_ID], [Payroll_Period_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Adjustment_Company_ID_Payroll_Line_ID] ON [Payroll].[Payroll_Adjustment] ([Company_ID], [Payroll_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payroll_Line_Company_ID_Payroll_Period_ID_Employee_ID] ON [Payroll].[Payroll_Line] ([Company_ID], [Payroll_Period_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Line_Employee_ID] ON [Payroll].[Payroll_Line] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Period_Attendance_Period_ID] ON [Payroll].[Payroll_Period] ([Attendance_Period_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payroll_Period_Company_ID_Payroll_Period_Code_Payroll_Period_Version_Number] ON [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_Code], [Payroll_Period_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Period_Company_ID_Salary_Policy_ID] ON [Payroll].[Payroll_Period] ([Company_ID], [Salary_Policy_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Salary_Policy_Company_ID_Salary_Policy_Code_Salary_Policy_Version_Number] ON [Payroll].[Salary_Policy] ([Company_ID], [Salary_Policy_Code], [Salary_Policy_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    INSERT INTO [Payroll].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111091406_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

