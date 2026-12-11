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
    VALUES (N'20261111084512_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE TABLE [Attendance].[Time_Clock_Device] (
        [Time_Clock_Device_ID] uniqueidentifier NOT NULL,
        [Time_Clock_Device_Serial_Number] nvarchar(50) NOT NULL,
        [Time_Clock_Device_Name] nvarchar(200) NOT NULL,
        [Department_ID] uniqueidentifier NULL,
        [Time_Clock_Device_Time_Zone_Offset_Minutes] int NOT NULL,
        [Time_Clock_Device_Allowed_Address] nvarchar(100) NULL,
        [Time_Clock_Device_Status] nvarchar(30) NOT NULL,
        [Time_Clock_Device_Last_Seen_At] datetimeoffset NULL,
        [Time_Clock_Device_Last_Address] nvarchar(64) NULL,
        [Time_Clock_Device_Info] nvarchar(500) NULL,
        [Time_Clock_Device_Created_At] datetimeoffset NOT NULL,
        [Time_Clock_Device_Created_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Device_Updated_At] datetimeoffset NULL,
        [Time_Clock_Device_Updated_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Device_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Time_Clock_Device] PRIMARY KEY ([Time_Clock_Device_ID]),
        CONSTRAINT [AK_Time_Clock_Device_Company_ID_Time_Clock_Device_ID] UNIQUE ([Company_ID], [Time_Clock_Device_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE TABLE [Attendance].[Time_Clock_Enrollment] (
        [Time_Clock_Enrollment_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Time_Clock_Enrollment_PIN] nvarchar(50) NOT NULL,
        [Time_Clock_Enrollment_Status] nvarchar(30) NOT NULL,
        [Time_Clock_Enrollment_Created_At] datetimeoffset NOT NULL,
        [Time_Clock_Enrollment_Created_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Enrollment_Updated_At] datetimeoffset NULL,
        [Time_Clock_Enrollment_Updated_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Enrollment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Time_Clock_Enrollment] PRIMARY KEY ([Time_Clock_Enrollment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE TABLE [Attendance].[Time_Clock_Batch] (
        [Time_Clock_Batch_ID] uniqueidentifier NOT NULL,
        [Time_Clock_Device_ID] uniqueidentifier NOT NULL,
        [Time_Clock_Batch_Received_At] datetimeoffset NOT NULL,
        [Time_Clock_Batch_Payload] nvarchar(max) NOT NULL,
        [Time_Clock_Batch_Line_Count] int NOT NULL,
        [Time_Clock_Batch_Created_Count] int NOT NULL,
        [Time_Clock_Batch_Duplicate_Count] int NOT NULL,
        [Time_Clock_Batch_Error_Count] int NOT NULL,
        [Time_Clock_Batch_Error_Detail] nvarchar(max) NULL,
        [Time_Clock_Batch_Created_At] datetimeoffset NOT NULL,
        [Time_Clock_Batch_Created_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Batch_Updated_At] datetimeoffset NULL,
        [Time_Clock_Batch_Updated_By_User_ID] uniqueidentifier NULL,
        [Time_Clock_Batch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Time_Clock_Batch] PRIMARY KEY ([Time_Clock_Batch_ID]),
        CONSTRAINT [FK_Time_Clock_Batch_Time_Clock_Device_Company_ID_Time_Clock_Device_ID] FOREIGN KEY ([Company_ID], [Time_Clock_Device_ID]) REFERENCES [Attendance].[Time_Clock_Device] ([Company_ID], [Time_Clock_Device_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE INDEX [IX_Time_Clock_Batch_Company_ID_Time_Clock_Device_ID_Time_Clock_Batch_Received_At] ON [Attendance].[Time_Clock_Batch] ([Company_ID], [Time_Clock_Device_ID], [Time_Clock_Batch_Received_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE INDEX [IX_Time_Clock_Device_Department_ID] ON [Attendance].[Time_Clock_Device] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Time_Clock_Device_Time_Clock_Device_Serial_Number] ON [Attendance].[Time_Clock_Device] ([Time_Clock_Device_Serial_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Time_Clock_Enrollment_Company_ID_Employee_ID] ON [Attendance].[Time_Clock_Enrollment] ([Company_ID], [Employee_ID]) WHERE [Time_Clock_Enrollment_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Time_Clock_Enrollment_Company_ID_Time_Clock_Enrollment_PIN] ON [Attendance].[Time_Clock_Enrollment] ([Company_ID], [Time_Clock_Enrollment_PIN]) WHERE [Time_Clock_Enrollment_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    CREATE INDEX [IX_Time_Clock_Enrollment_Employee_ID] ON [Attendance].[Time_Clock_Enrollment] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114022655_TimeClocks'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114022655_TimeClocks', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Roster] (
        [Roster_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Roster_Start_Date] date NOT NULL,
        [Roster_End_Date] date NOT NULL,
        [Roster_Version_Number] int NOT NULL,
        [Roster_Note] nvarchar(1000) NULL,
        [Roster_Status] nvarchar(30) NOT NULL,
        [Roster_Created_At] datetimeoffset NOT NULL,
        [Roster_Created_By_User_ID] uniqueidentifier NULL,
        [Roster_Updated_At] datetimeoffset NULL,
        [Roster_Updated_By_User_ID] uniqueidentifier NULL,
        [Roster_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Roster] PRIMARY KEY ([Roster_ID]),
        CONSTRAINT [AK_Roster_Company_ID_Roster_ID] UNIQUE ([Company_ID], [Roster_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Rotation_Pattern] (
        [Rotation_Pattern_ID] uniqueidentifier NOT NULL,
        [Rotation_Pattern_Code] nvarchar(30) NOT NULL,
        [Rotation_Pattern_Name] nvarchar(200) NOT NULL,
        [Rotation_Pattern_Definition] nvarchar(max) NOT NULL,
        [Rotation_Pattern_Status] nvarchar(30) NOT NULL,
        [Rotation_Pattern_Created_At] datetimeoffset NOT NULL,
        [Rotation_Pattern_Created_By_User_ID] uniqueidentifier NULL,
        [Rotation_Pattern_Updated_At] datetimeoffset NULL,
        [Rotation_Pattern_Updated_By_User_ID] uniqueidentifier NULL,
        [Rotation_Pattern_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Rotation_Pattern] PRIMARY KEY ([Rotation_Pattern_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Shift_Swap_Request] (
        [Shift_Swap_Request_ID] uniqueidentifier NOT NULL,
        [Shift_Swap_Request_Type] nvarchar(30) NOT NULL,
        [Requester_Employee_ID] uniqueidentifier NOT NULL,
        [Shift_Assignment_ID] uniqueidentifier NOT NULL,
        [Counterpart_Employee_ID] uniqueidentifier NOT NULL,
        [Counterpart_Assignment_ID] uniqueidentifier NULL,
        [Shift_Swap_Request_Reason] nvarchar(1000) NOT NULL,
        [Shift_Swap_Request_Responded_At] datetimeoffset NULL,
        [Shift_Swap_Request_Status] nvarchar(30) NOT NULL,
        [Shift_Swap_Request_Created_At] datetimeoffset NOT NULL,
        [Shift_Swap_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Shift_Swap_Request_Updated_At] datetimeoffset NULL,
        [Shift_Swap_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Shift_Swap_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Shift_Swap_Request] PRIMARY KEY ([Shift_Swap_Request_ID]),
        CONSTRAINT [FK_Shift_Swap_Request_Shift_Assignment_Company_ID_Counterpart_Assignment_ID] FOREIGN KEY ([Company_ID], [Counterpart_Assignment_ID]) REFERENCES [Attendance].[Shift_Assignment] ([Company_ID], [Shift_Assignment_ID]),
        CONSTRAINT [FK_Shift_Swap_Request_Shift_Assignment_Company_ID_Shift_Assignment_ID] FOREIGN KEY ([Company_ID], [Shift_Assignment_ID]) REFERENCES [Attendance].[Shift_Assignment] ([Company_ID], [Shift_Assignment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Staffing_Requirement] (
        [Staffing_Requirement_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Work_Shift_ID] uniqueidentifier NOT NULL,
        [Position_ID] uniqueidentifier NULL,
        [Staffing_Requirement_Min_Count] int NOT NULL,
        [Staffing_Requirement_Days_Of_Week] nvarchar(20) NOT NULL,
        [Staffing_Requirement_Status] nvarchar(30) NOT NULL,
        [Staffing_Requirement_Created_At] datetimeoffset NOT NULL,
        [Staffing_Requirement_Created_By_User_ID] uniqueidentifier NULL,
        [Staffing_Requirement_Updated_At] datetimeoffset NULL,
        [Staffing_Requirement_Updated_By_User_ID] uniqueidentifier NULL,
        [Staffing_Requirement_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Staffing_Requirement] PRIMARY KEY ([Staffing_Requirement_ID]),
        CONSTRAINT [FK_Staffing_Requirement_Work_Shift_Company_ID_Work_Shift_ID] FOREIGN KEY ([Company_ID], [Work_Shift_ID]) REFERENCES [Attendance].[Work_Shift] ([Company_ID], [Work_Shift_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Work_Shift_Setting] (
        [Work_Shift_Setting_ID] uniqueidentifier NOT NULL,
        [Work_Shift_ID] uniqueidentifier NOT NULL,
        [Work_Shift_Setting_Kind] nvarchar(30) NOT NULL,
        [Work_Shift_Setting_Is_Night] bit NOT NULL,
        [Work_Shift_Setting_Rest_After_Minutes] int NOT NULL,
        [Work_Shift_Setting_Created_At] datetimeoffset NOT NULL,
        [Work_Shift_Setting_Created_By_User_ID] uniqueidentifier NULL,
        [Work_Shift_Setting_Updated_At] datetimeoffset NULL,
        [Work_Shift_Setting_Updated_By_User_ID] uniqueidentifier NULL,
        [Work_Shift_Setting_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Work_Shift_Setting] PRIMARY KEY ([Work_Shift_Setting_ID]),
        CONSTRAINT [FK_Work_Shift_Setting_Work_Shift_Company_ID_Work_Shift_ID] FOREIGN KEY ([Company_ID], [Work_Shift_ID]) REFERENCES [Attendance].[Work_Shift] ([Company_ID], [Work_Shift_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE TABLE [Attendance].[Roster_Entry] (
        [Roster_Entry_ID] uniqueidentifier NOT NULL,
        [Roster_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Roster_Entry_Work_Date] date NOT NULL,
        [Work_Shift_ID] uniqueidentifier NOT NULL,
        [Roster_Entry_Source] nvarchar(30) NOT NULL,
        [Shift_Assignment_ID] uniqueidentifier NULL,
        [Roster_Entry_Status] nvarchar(30) NOT NULL,
        [Roster_Entry_Created_At] datetimeoffset NOT NULL,
        [Roster_Entry_Created_By_User_ID] uniqueidentifier NULL,
        [Roster_Entry_Updated_At] datetimeoffset NULL,
        [Roster_Entry_Updated_By_User_ID] uniqueidentifier NULL,
        [Roster_Entry_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Roster_Entry] PRIMARY KEY ([Roster_Entry_ID]),
        CONSTRAINT [FK_Roster_Entry_Roster_Company_ID_Roster_ID] FOREIGN KEY ([Company_ID], [Roster_ID]) REFERENCES [Attendance].[Roster] ([Company_ID], [Roster_ID]),
        CONSTRAINT [FK_Roster_Entry_Shift_Assignment_Company_ID_Shift_Assignment_ID] FOREIGN KEY ([Company_ID], [Shift_Assignment_ID]) REFERENCES [Attendance].[Shift_Assignment] ([Company_ID], [Shift_Assignment_ID]),
        CONSTRAINT [FK_Roster_Entry_Work_Shift_Company_ID_Work_Shift_ID] FOREIGN KEY ([Company_ID], [Work_Shift_ID]) REFERENCES [Attendance].[Work_Shift] ([Company_ID], [Work_Shift_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Roster_Company_ID_Department_ID_Roster_Start_Date_Roster_Version_Number] ON [Attendance].[Roster] ([Company_ID], [Department_ID], [Roster_Start_Date], [Roster_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Roster_Department_ID] ON [Attendance].[Roster] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Roster_Entry_Company_ID_Roster_ID_Employee_ID_Roster_Entry_Work_Date] ON [Attendance].[Roster_Entry] ([Company_ID], [Roster_ID], [Employee_ID], [Roster_Entry_Work_Date]) WHERE [Roster_Entry_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Roster_Entry_Company_ID_Shift_Assignment_ID] ON [Attendance].[Roster_Entry] ([Company_ID], [Shift_Assignment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Roster_Entry_Company_ID_Work_Shift_ID] ON [Attendance].[Roster_Entry] ([Company_ID], [Work_Shift_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Roster_Entry_Employee_ID] ON [Attendance].[Roster_Entry] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Rotation_Pattern_Company_ID_Rotation_Pattern_Code] ON [Attendance].[Rotation_Pattern] ([Company_ID], [Rotation_Pattern_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Company_ID_Counterpart_Assignment_ID] ON [Attendance].[Shift_Swap_Request] ([Company_ID], [Counterpart_Assignment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Company_ID_Counterpart_Employee_ID] ON [Attendance].[Shift_Swap_Request] ([Company_ID], [Counterpart_Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Company_ID_Requester_Employee_ID] ON [Attendance].[Shift_Swap_Request] ([Company_ID], [Requester_Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Company_ID_Shift_Assignment_ID] ON [Attendance].[Shift_Swap_Request] ([Company_ID], [Shift_Assignment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Counterpart_Employee_ID] ON [Attendance].[Shift_Swap_Request] ([Counterpart_Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Shift_Swap_Request_Requester_Employee_ID] ON [Attendance].[Shift_Swap_Request] ([Requester_Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Staffing_Requirement_Company_ID_Work_Shift_ID] ON [Attendance].[Staffing_Requirement] ([Company_ID], [Work_Shift_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Staffing_Requirement_Department_ID] ON [Attendance].[Staffing_Requirement] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE INDEX [IX_Staffing_Requirement_Position_ID] ON [Attendance].[Staffing_Requirement] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Work_Shift_Setting_Company_ID_Work_Shift_ID] ON [Attendance].[Work_Shift_Setting] ([Company_ID], [Work_Shift_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114024835_Rostering'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114024835_Rostering', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    ALTER TABLE [Attendance].[Attendance_Raw] ADD CONSTRAINT [AK_Attendance_Raw_Company_ID_Attendance_Raw_ID] UNIQUE ([Company_ID], [Attendance_Raw_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance_Geofence] (
        [Attendance_Geofence_ID] uniqueidentifier NOT NULL,
        [Attendance_Geofence_Code] nvarchar(50) NOT NULL,
        [Attendance_Geofence_Name] nvarchar(200) NOT NULL,
        [Attendance_Geofence_Latitude] decimal(9,6) NOT NULL,
        [Attendance_Geofence_Longitude] decimal(9,6) NOT NULL,
        [Attendance_Geofence_Radius_Meters] int NOT NULL,
        [Department_ID] uniqueidentifier NULL,
        [Attendance_Geofence_Status] nvarchar(30) NOT NULL,
        [Attendance_Geofence_Created_At] datetimeoffset NOT NULL,
        [Attendance_Geofence_Created_By_User_ID] uniqueidentifier NULL,
        [Attendance_Geofence_Updated_At] datetimeoffset NULL,
        [Attendance_Geofence_Updated_By_User_ID] uniqueidentifier NULL,
        [Attendance_Geofence_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attendance_Geofence] PRIMARY KEY ([Attendance_Geofence_ID]),
        CONSTRAINT [AK_Attendance_Geofence_Company_ID_Attendance_Geofence_ID] UNIQUE ([Company_ID], [Attendance_Geofence_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE TABLE [Attendance].[Mobile_Punch] (
        [Mobile_Punch_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Mobile_Punch_Client_Event_ID] nvarchar(100) NOT NULL,
        [Mobile_Punch_Occurred_At] datetimeoffset NOT NULL,
        [Mobile_Punch_Client_Time] datetimeoffset NULL,
        [Mobile_Punch_Latitude] decimal(9,6) NULL,
        [Mobile_Punch_Longitude] decimal(9,6) NULL,
        [Mobile_Punch_Accuracy_Meters] int NULL,
        [Mobile_Punch_Is_Mocked] bit NOT NULL,
        [Attendance_Geofence_ID] uniqueidentifier NULL,
        [Mobile_Punch_Distance_Meters] int NULL,
        [Mobile_Punch_Review_Reason] nvarchar(100) NULL,
        [Mobile_Punch_Device_Info] nvarchar(200) NULL,
        [Mobile_Punch_Status] nvarchar(30) NOT NULL,
        [Reviewed_By_User_ID] uniqueidentifier NULL,
        [Mobile_Punch_Reviewed_At] datetimeoffset NULL,
        [Mobile_Punch_Review_Note] nvarchar(500) NULL,
        [Attendance_Raw_ID] uniqueidentifier NULL,
        [Mobile_Punch_Created_At] datetimeoffset NOT NULL,
        [Mobile_Punch_Created_By_User_ID] uniqueidentifier NULL,
        [Mobile_Punch_Updated_At] datetimeoffset NULL,
        [Mobile_Punch_Updated_By_User_ID] uniqueidentifier NULL,
        [Mobile_Punch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Mobile_Punch] PRIMARY KEY ([Mobile_Punch_ID]),
        CONSTRAINT [FK_Mobile_Punch_Attendance_Geofence_Company_ID_Attendance_Geofence_ID] FOREIGN KEY ([Company_ID], [Attendance_Geofence_ID]) REFERENCES [Attendance].[Attendance_Geofence] ([Company_ID], [Attendance_Geofence_ID]),
        CONSTRAINT [FK_Mobile_Punch_Attendance_Raw_Company_ID_Attendance_Raw_ID] FOREIGN KEY ([Company_ID], [Attendance_Raw_ID]) REFERENCES [Attendance].[Attendance_Raw] ([Company_ID], [Attendance_Raw_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Attendance_Geofence_Company_ID_Attendance_Geofence_Code] ON [Attendance].[Attendance_Geofence] ([Company_ID], [Attendance_Geofence_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Attendance_Geofence_Department_ID] ON [Attendance].[Attendance_Geofence] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Company_ID_Attendance_Geofence_ID] ON [Attendance].[Mobile_Punch] ([Company_ID], [Attendance_Geofence_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Company_ID_Attendance_Raw_ID] ON [Attendance].[Mobile_Punch] ([Company_ID], [Attendance_Raw_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Company_ID_Employee_ID_Mobile_Punch_Occurred_At] ON [Attendance].[Mobile_Punch] ([Company_ID], [Employee_ID], [Mobile_Punch_Occurred_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Mobile_Punch_Company_ID_Mobile_Punch_Client_Event_ID] ON [Attendance].[Mobile_Punch] ([Company_ID], [Mobile_Punch_Client_Event_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Company_ID_Mobile_Punch_Status_Mobile_Punch_Occurred_At] ON [Attendance].[Mobile_Punch] ([Company_ID], [Mobile_Punch_Status], [Mobile_Punch_Occurred_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Employee_ID] ON [Attendance].[Mobile_Punch] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Reviewed_By_User_ID] ON [Attendance].[Mobile_Punch] ([Reviewed_By_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160822_MobilePunches'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114160822_MobilePunches', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Comm_Key] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Connection_Mode] nvarchar(30) NOT NULL DEFAULT N'Push';
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Last_Sync_At] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Last_Sync_Error] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Network_Address] nvarchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    ALTER TABLE [Attendance].[Time_Clock_Device] ADD [Time_Clock_Device_Port] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122190055_TimeClockPull'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261122190055_TimeClockPull', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014526_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Leave_Request_Company_ID_Leave_Request_Status_Leave_Request_Start_At] ON [Attendance].[Leave_Request] ([Company_ID], [Leave_Request_Status], [Leave_Request_Start_At]) INCLUDE ([Leave_Request_End_At], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014526_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Attendance_Company_ID_Attendance_Work_Date] ON [Attendance].[Attendance] ([Company_ID], [Attendance_Work_Date]) INCLUDE ([Attendance_Status], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014526_PerformanceIndexes'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129014526_PerformanceIndexes', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    ALTER TABLE [Attendance].[Mobile_Punch] ADD CONSTRAINT [AK_Mobile_Punch_Company_ID_Mobile_Punch_ID] UNIQUE ([Company_ID], [Mobile_Punch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE TABLE [Attendance].[Biometric_Consent] (
        [Biometric_Consent_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Biometric_Consent_Action] nvarchar(20) NOT NULL,
        [Biometric_Consent_Text_Version] nvarchar(20) NOT NULL,
        [Biometric_Consent_At] datetimeoffset NOT NULL,
        [Biometric_Consent_Device_Info] nvarchar(200) NULL,
        [Biometric_Consent_Created_At] datetimeoffset NOT NULL,
        [Biometric_Consent_Created_By_User_ID] uniqueidentifier NULL,
        [Biometric_Consent_Updated_At] datetimeoffset NULL,
        [Biometric_Consent_Updated_By_User_ID] uniqueidentifier NULL,
        [Biometric_Consent_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Biometric_Consent] PRIMARY KEY ([Biometric_Consent_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE TABLE [Attendance].[Employee_Face_Profile] (
        [Employee_Face_Profile_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Face_Profile_Status] nvarchar(30) NOT NULL,
        [Employee_Face_Profile_Embedding] nvarchar(max) NOT NULL,
        [Employee_Face_Profile_Photo_Key] nvarchar(400) NOT NULL,
        [Employee_Face_Profile_Quality] decimal(5,4) NOT NULL,
        [Decided_By_User_ID] uniqueidentifier NULL,
        [Employee_Face_Profile_Decided_At] datetimeoffset NULL,
        [Employee_Face_Profile_Decision_Note] nvarchar(500) NULL,
        [Employee_Face_Profile_Created_At] datetimeoffset NOT NULL,
        [Employee_Face_Profile_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Face_Profile_Updated_At] datetimeoffset NULL,
        [Employee_Face_Profile_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Face_Profile_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Face_Profile] PRIMARY KEY ([Employee_Face_Profile_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE TABLE [Attendance].[Face_Challenge] (
        [Face_Challenge_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Face_Challenge_Nonce] nvarchar(64) NOT NULL,
        [Face_Challenge_Purpose] nvarchar(20) NOT NULL,
        [Face_Challenge_Direction] nvarchar(10) NOT NULL,
        [Face_Challenge_Expires_At] datetimeoffset NOT NULL,
        [Face_Challenge_Used_At] datetimeoffset NULL,
        [Face_Challenge_Created_At] datetimeoffset NOT NULL,
        [Face_Challenge_Created_By_User_ID] uniqueidentifier NULL,
        [Face_Challenge_Updated_At] datetimeoffset NULL,
        [Face_Challenge_Updated_By_User_ID] uniqueidentifier NULL,
        [Face_Challenge_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Face_Challenge] PRIMARY KEY ([Face_Challenge_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE TABLE [Attendance].[Mobile_Punch_Face] (
        [Mobile_Punch_Face_ID] uniqueidentifier NOT NULL,
        [Mobile_Punch_ID] uniqueidentifier NOT NULL,
        [Mobile_Punch_Face_Result] nvarchar(30) NOT NULL,
        [Mobile_Punch_Face_Score] decimal(5,4) NULL,
        [Mobile_Punch_Face_Selfie_Key] nvarchar(400) NULL,
        [Mobile_Punch_Face_Created_At] datetimeoffset NOT NULL,
        [Mobile_Punch_Face_Created_By_User_ID] uniqueidentifier NULL,
        [Mobile_Punch_Face_Updated_At] datetimeoffset NULL,
        [Mobile_Punch_Face_Updated_By_User_ID] uniqueidentifier NULL,
        [Mobile_Punch_Face_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Mobile_Punch_Face] PRIMARY KEY ([Mobile_Punch_Face_ID]),
        CONSTRAINT [FK_Mobile_Punch_Face_Mobile_Punch_Company_ID_Mobile_Punch_ID] FOREIGN KEY ([Company_ID], [Mobile_Punch_ID]) REFERENCES [Attendance].[Mobile_Punch] ([Company_ID], [Mobile_Punch_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Biometric_Consent_Company_ID_Employee_ID_Biometric_Consent_At] ON [Attendance].[Biometric_Consent] ([Company_ID], [Employee_ID], [Biometric_Consent_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Biometric_Consent_Employee_ID] ON [Attendance].[Biometric_Consent] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Employee_Face_Profile_Company_ID_Employee_ID_Employee_Face_Profile_Status] ON [Attendance].[Employee_Face_Profile] ([Company_ID], [Employee_ID], [Employee_Face_Profile_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Employee_Face_Profile_Decided_By_User_ID] ON [Attendance].[Employee_Face_Profile] ([Decided_By_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Employee_Face_Profile_Employee_ID] ON [Attendance].[Employee_Face_Profile] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Face_Challenge_Employee_ID] ON [Attendance].[Face_Challenge] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Face_Challenge_Face_Challenge_Nonce] ON [Attendance].[Face_Challenge] ([Face_Challenge_Nonce]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE INDEX [IX_Mobile_Punch_Face_Company_ID_Mobile_Punch_ID] ON [Attendance].[Mobile_Punch_Face] ([Company_ID], [Mobile_Punch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Mobile_Punch_Face_Mobile_Punch_ID] ON [Attendance].[Mobile_Punch_Face] ([Mobile_Punch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206021239_FacePunch'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206021239_FacePunch', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    DROP INDEX [IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date] ON [Attendance].[Shift_Assignment];
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    ALTER TABLE [Attendance].[Rotation_Pattern] ADD CONSTRAINT [AK_Rotation_Pattern_Company_ID_Rotation_Pattern_ID] UNIQUE ([Company_ID], [Rotation_Pattern_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE TABLE [Attendance].[Attendance_Extra_Shift] (
        [Attendance_Extra_Shift_ID] uniqueidentifier NOT NULL,
        [Attendance_ID] uniqueidentifier NOT NULL,
        [Attendance_Extra_Shift_Duty_Count] int NOT NULL,
        [Attendance_Extra_Shift_Duty_Minutes] int NOT NULL,
        [Attendance_Extra_Shift_Overtime_Minutes] int NOT NULL,
        [Attendance_Extra_Shift_Overtime_Only] bit NOT NULL,
        [Attendance_Extra_Shift_Codes] nvarchar(200) NULL,
        [Attendance_Extra_Shift_Created_At] datetimeoffset NOT NULL,
        [Attendance_Extra_Shift_Created_By_User_ID] uniqueidentifier NULL,
        [Attendance_Extra_Shift_Updated_At] datetimeoffset NULL,
        [Attendance_Extra_Shift_Updated_By_User_ID] uniqueidentifier NULL,
        [Attendance_Extra_Shift_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Attendance_Extra_Shift] PRIMARY KEY ([Attendance_Extra_Shift_ID]),
        CONSTRAINT [FK_Attendance_Extra_Shift_Attendance_Company_ID_Attendance_ID] FOREIGN KEY ([Company_ID], [Attendance_ID]) REFERENCES [Attendance].[Attendance] ([Company_ID], [Attendance_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE TABLE [Attendance].[Work_Schedule] (
        [Work_Schedule_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Rotation_Pattern_ID] uniqueidentifier NOT NULL,
        [Work_Schedule_Effective_From] date NOT NULL,
        [Work_Schedule_Effective_To] date NULL,
        [Work_Schedule_Status] nvarchar(30) NOT NULL,
        [Work_Schedule_Created_At] datetimeoffset NOT NULL,
        [Work_Schedule_Created_By_User_ID] uniqueidentifier NULL,
        [Work_Schedule_Updated_At] datetimeoffset NULL,
        [Work_Schedule_Updated_By_User_ID] uniqueidentifier NULL,
        [Work_Schedule_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Work_Schedule] PRIMARY KEY ([Work_Schedule_ID]),
        CONSTRAINT [FK_Work_Schedule_Rotation_Pattern_Company_ID_Rotation_Pattern_ID] FOREIGN KEY ([Company_ID], [Rotation_Pattern_ID]) REFERENCES [Attendance].[Rotation_Pattern] ([Company_ID], [Rotation_Pattern_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date] ON [Attendance].[Shift_Assignment] ([Company_ID], [Employee_ID], [Shift_Assignment_Work_Date]) WHERE [Shift_Assignment_Status] = N''Planned''');
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Attendance_Extra_Shift_Attendance_ID] ON [Attendance].[Attendance_Extra_Shift] ([Attendance_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE INDEX [IX_Attendance_Extra_Shift_Company_ID_Attendance_ID] ON [Attendance].[Attendance_Extra_Shift] ([Company_ID], [Attendance_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE INDEX [IX_Work_Schedule_Company_ID_Employee_ID_Work_Schedule_Effective_From] ON [Attendance].[Work_Schedule] ([Company_ID], [Employee_ID], [Work_Schedule_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE INDEX [IX_Work_Schedule_Company_ID_Rotation_Pattern_ID] ON [Attendance].[Work_Schedule] ([Company_ID], [Rotation_Pattern_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    CREATE INDEX [IX_Work_Schedule_Employee_ID] ON [Attendance].[Work_Schedule] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Attendance].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211121626_WorkScheduleExtraShift'
)
BEGIN
    INSERT INTO [Attendance].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211121626_WorkScheduleExtraShift', N'10.0.15');
END;

COMMIT;
GO

