IF OBJECT_ID(N'[Attendance].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Attendance') IS NULL EXEC(N'CREATE SCHEMA [Attendance];');
    CREATE TABLE [Attendance].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Attendance') IS NULL EXEC(N'CREATE SCHEMA [Attendance];');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance_Period] (
        [Attendance_Period_ID] uniqueidentifier NOT NULL,
        [Attendance_Period_Code] nvarchar(30) NOT NULL,
        [Attendance_Period_Start_Date] date NOT NULL,
        [Attendance_Period_End_Date] date NOT NULL,
        [Attendance_Period_Version_Number] int NOT NULL,
        [Attendance_Period_Status] nvarchar(30) NOT NULL,
        [Attendance_Period_Created_At] datetimeoffset NOT NULL,
        [Attendance_Period_Created_By_User_ID] uniqueidentifier NULL,
        [Attendance_Period_Updated_At] datetimeoffset NULL,
        [Attendance_Period_Updated_By_User_ID] uniqueidentifier NULL,
        [Attendance_Period_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attendance_Period] PRIMARY KEY ([Attendance_Period_ID]),
        CONSTRAINT [AK_Attendance_Period_Company_ID_Attendance_Period_ID] UNIQUE ([Company_ID], [Attendance_Period_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance_Raw] (
        [Attendance_Raw_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Attendance_Raw_Source] nvarchar(100) NOT NULL,
        [Attendance_Raw_Source_Event_ID] nvarchar(150) NOT NULL,
        [Attendance_Raw_Occurred_At] datetimeoffset NOT NULL,
        [Attendance_Raw_Payload_Hash] char(64) NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Attendance_Raw_Created_At] datetimeoffset NOT NULL,
        [Attendance_Raw_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Attendance_Raw] PRIMARY KEY ([Attendance_Raw_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Leave_Request] (
        [Leave_Request_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Leave_Request_Type] nvarchar(50) NOT NULL,
        [Leave_Request_Start_At] datetimeoffset NOT NULL,
        [Leave_Request_End_At] datetimeoffset NOT NULL,
        [Leave_Request_Reason] nvarchar(1000) NULL,
        [Leave_Request_Status] nvarchar(30) NOT NULL,
        [Leave_Request_Created_At] datetimeoffset NOT NULL,
        [Leave_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Leave_Request_Updated_At] datetimeoffset NULL,
        [Leave_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Leave_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Leave_Request] PRIMARY KEY ([Leave_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Work_Shift] (
        [Work_Shift_ID] uniqueidentifier NOT NULL,
        [Work_Shift_Code] nvarchar(30) NOT NULL,
        [Work_Shift_Name] nvarchar(200) NOT NULL,
        [Work_Shift_Start_Time] time(0) NOT NULL,
        [Work_Shift_End_Time] time(0) NOT NULL,
        [Work_Shift_Crosses_Midnight] bit NOT NULL,
        [Work_Shift_Break_Minutes] int NOT NULL,
        [Work_Shift_Created_At] datetimeoffset NOT NULL,
        [Work_Shift_Created_By_User_ID] uniqueidentifier NULL,
        [Work_Shift_Updated_At] datetimeoffset NULL,
        [Work_Shift_Updated_By_User_ID] uniqueidentifier NULL,
        [Work_Shift_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Work_Shift] PRIMARY KEY ([Work_Shift_ID]),
        CONSTRAINT [AK_Work_Shift_Company_ID_Work_Shift_ID] UNIQUE ([Company_ID], [Work_Shift_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Shift_Assignment] (
        [Shift_Assignment_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Work_Shift_ID] uniqueidentifier NOT NULL,
        [Shift_Assignment_Work_Date] date NOT NULL,
        [Shift_Assignment_Status] nvarchar(30) NOT NULL,
        [Shift_Assignment_Created_At] datetimeoffset NOT NULL,
        [Shift_Assignment_Created_By_User_ID] uniqueidentifier NULL,
        [Shift_Assignment_Updated_At] datetimeoffset NULL,
        [Shift_Assignment_Updated_By_User_ID] uniqueidentifier NULL,
        [Shift_Assignment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Shift_Assignment] PRIMARY KEY ([Shift_Assignment_ID]),
        CONSTRAINT [AK_Shift_Assignment_Company_ID_Shift_Assignment_ID] UNIQUE ([Company_ID], [Shift_Assignment_ID]),
        CONSTRAINT [FK_Shift_Assignment_Work_Shift_Company_ID_Work_Shift_ID] FOREIGN KEY ([Company_ID], [Work_Shift_ID]) REFERENCES [Attendance].[Work_Shift] ([Company_ID], [Work_Shift_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance] (
        [Attendance_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Shift_Assignment_ID] uniqueidentifier NULL,
        [Attendance_Period_ID] uniqueidentifier NOT NULL,
        [Attendance_Work_Date] date NOT NULL,
        [Attendance_Worked_Minutes] int NOT NULL,
        [Attendance_Approved_Overtime_Minutes] int NOT NULL,
        [Attendance_Rule_Version] nvarchar(50) NOT NULL,
        [Attendance_Status] nvarchar(30) NOT NULL,
        [Attendance_Created_At] datetimeoffset NOT NULL,
        [Attendance_Created_By_User_ID] uniqueidentifier NULL,
        [Attendance_Updated_At] datetimeoffset NULL,
        [Attendance_Updated_By_User_ID] uniqueidentifier NULL,
        [Attendance_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attendance] PRIMARY KEY ([Attendance_ID]),
        CONSTRAINT [AK_Attendance_Company_ID_Attendance_ID] UNIQUE ([Company_ID], [Attendance_ID]),
        CONSTRAINT [FK_Attendance_Attendance_Period_Company_ID_Attendance_Period_ID] FOREIGN KEY ([Company_ID], [Attendance_Period_ID]) REFERENCES [Attendance].[Attendance_Period] ([Company_ID], [Attendance_Period_ID]),
        CONSTRAINT [FK_Attendance_Shift_Assignment_Company_ID_Shift_Assignment_ID] FOREIGN KEY ([Company_ID], [Shift_Assignment_ID]) REFERENCES [Attendance].[Shift_Assignment] ([Company_ID], [Shift_Assignment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance_Adjustment] (
        [Attendance_Adjustment_ID] uniqueidentifier NOT NULL,
        [Attendance_ID] uniqueidentifier NOT NULL,
        [Attendance_Adjustment_Reason] nvarchar(1000) NOT NULL,
        [Attendance_Adjustment_Proposed_Value] nvarchar(max) NOT NULL,
        [Attendance_Adjustment_Status] nvarchar(30) NOT NULL,
        [Attendance_Adjustment_Created_At] datetimeoffset NOT NULL,
        [Attendance_Adjustment_Created_By_User_ID] uniqueidentifier NULL,
        [Attendance_Adjustment_Updated_At] datetimeoffset NULL,
        [Attendance_Adjustment_Updated_By_User_ID] uniqueidentifier NULL,
        [Attendance_Adjustment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attendance_Adjustment] PRIMARY KEY ([Attendance_Adjustment_ID]),
        CONSTRAINT [FK_Attendance_Adjustment_Attendance_Company_ID_Attendance_ID] FOREIGN KEY ([Company_ID], [Attendance_ID]) REFERENCES [Attendance].[Attendance] ([Company_ID], [Attendance_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Attendance_Company_ID_Attendance_Period_ID_Employee_ID_Attendance_Work_Date] ON [Attendance].[Attendance] ([Company_ID], [Attendance_Period_ID], [Employee_ID], [Attendance_Work_Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attendance_Company_ID_Shift_Assignment_ID] ON [Attendance].[Attendance] ([Company_ID], [Shift_Assignment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attendance_Employee_ID] ON [Attendance].[Attendance] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attendance_Adjustment_Company_ID_Attendance_ID] ON [Attendance].[Attendance_Adjustment] ([Company_ID], [Attendance_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Attendance_Period_Company_ID_Attendance_Period_Code_Attendance_Period_Version_Number] ON [Attendance].[Attendance_Period] ([Company_ID], [Attendance_Period_Code], [Attendance_Period_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Attendance_Raw_Company_ID_Attendance_Raw_Source_Attendance_Raw_Source_Event_ID] ON [Attendance].[Attendance_Raw] ([Company_ID], [Attendance_Raw_Source], [Attendance_Raw_Source_Event_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attendance_Raw_Company_ID_Employee_ID_Attendance_Raw_Occurred_At] ON [Attendance].[Attendance_Raw] ([Company_ID], [Employee_ID], [Attendance_Raw_Occurred_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Attendance_Raw_Employee_ID] ON [Attendance].[Attendance_Raw] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Leave_Request_Company_ID_Employee_ID_Leave_Request_Start_At] ON [Attendance].[Leave_Request] ([Company_ID], [Employee_ID], [Leave_Request_Start_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Leave_Request_Employee_ID] ON [Attendance].[Leave_Request] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date] ON [Attendance].[Shift_Assignment] ([Company_ID], [Employee_ID], [Shift_Assignment_Work_Date]) WHERE [Shift_Assignment_Status] = N''Planned''');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Shift_Assignment_Company_ID_Work_Shift_ID] ON [Attendance].[Shift_Assignment] ([Company_ID], [Work_Shift_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Shift_Assignment_Employee_ID] ON [Attendance].[Shift_Assignment] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Work_Shift_Company_ID_Work_Shift_Code] ON [Attendance].[Work_Shift] ([Company_ID], [Work_Shift_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111084512_InitialCreate'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111084512_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

