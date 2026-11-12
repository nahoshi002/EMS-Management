IF OBJECT_ID(N'[Project].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Project') IS NULL EXEC(N'CREATE SCHEMA [Project];');
    CREATE TABLE [Project].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Project') IS NULL EXEC(N'CREATE SCHEMA [Project];');
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project] (
        [Project_ID] uniqueidentifier NOT NULL,
        [Project_Code] nvarchar(30) NOT NULL,
        [Project_Name] nvarchar(200) NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Project_Start_Date] date NOT NULL,
        [Project_End_Date] date NULL,
        [Project_Baseline_Version] int NOT NULL,
        [Project_Status] nvarchar(30) NOT NULL,
        [Project_Created_At] datetimeoffset NOT NULL,
        [Project_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Updated_At] datetimeoffset NULL,
        [Project_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project] PRIMARY KEY ([Project_ID]),
        CONSTRAINT [AK_Project_Company_ID_Project_ID] UNIQUE ([Company_ID], [Project_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Labor_Rate] (
        [Project_Labor_Rate_ID] uniqueidentifier NOT NULL,
        [Position_ID] uniqueidentifier NOT NULL,
        [Project_Labor_Rate_Hourly_Rate] decimal(18,2) NOT NULL,
        [Project_Labor_Rate_Currency_Code] nvarchar(3) NOT NULL,
        [Project_Labor_Rate_Effective_From] date NOT NULL,
        [Project_Labor_Rate_Effective_To] date NULL,
        [Project_Labor_Rate_Created_At] datetimeoffset NOT NULL,
        [Project_Labor_Rate_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Labor_Rate_Updated_At] datetimeoffset NULL,
        [Project_Labor_Rate_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Labor_Rate_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Labor_Rate] PRIMARY KEY ([Project_Labor_Rate_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Baseline] (
        [Project_Baseline_ID] uniqueidentifier NOT NULL,
        [Project_ID] uniqueidentifier NOT NULL,
        [Project_Baseline_Version_Number] int NOT NULL,
        [Project_Baseline_Objective] nvarchar(2000) NOT NULL,
        [Project_Baseline_Scope] nvarchar(4000) NOT NULL,
        [Project_Baseline_Deliverables] nvarchar(4000) NOT NULL,
        [Project_Baseline_Start_Date] date NOT NULL,
        [Project_Baseline_End_Date] date NULL,
        [Project_Baseline_Budget_Amount] decimal(18,2) NULL,
        [Project_Baseline_Currency_Code] nvarchar(3) NULL,
        [Project_Baseline_Plan_Snapshot] nvarchar(max) NOT NULL,
        [Project_Baseline_Change_Reason] nvarchar(1000) NULL,
        [Project_Baseline_Status] nvarchar(30) NOT NULL,
        [Project_Baseline_Approved_At] datetimeoffset NULL,
        [Project_Baseline_Created_At] datetimeoffset NOT NULL,
        [Project_Baseline_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Baseline_Updated_At] datetimeoffset NULL,
        [Project_Baseline_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Baseline_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Baseline] PRIMARY KEY ([Project_Baseline_ID]),
        CONSTRAINT [FK_Project_Baseline_Project_Company_ID_Project_ID] FOREIGN KEY ([Company_ID], [Project_ID]) REFERENCES [Project].[Project] ([Company_ID], [Project_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Milestone] (
        [Project_Milestone_ID] uniqueidentifier NOT NULL,
        [Project_ID] uniqueidentifier NOT NULL,
        [Project_Milestone_Name] nvarchar(200) NOT NULL,
        [Project_Milestone_Due_Date] date NOT NULL,
        [Project_Milestone_Acceptance_Result] nvarchar(100) NULL,
        [Document_ID] uniqueidentifier NULL,
        [Project_Milestone_Status] nvarchar(30) NOT NULL,
        [Project_Milestone_Created_At] datetimeoffset NOT NULL,
        [Project_Milestone_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Milestone_Updated_At] datetimeoffset NULL,
        [Project_Milestone_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Milestone_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Milestone] PRIMARY KEY ([Project_Milestone_ID]),
        CONSTRAINT [FK_Project_Milestone_Project_Company_ID_Project_ID] FOREIGN KEY ([Company_ID], [Project_ID]) REFERENCES [Project].[Project] ([Company_ID], [Project_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Task] (
        [Project_Task_ID] uniqueidentifier NOT NULL,
        [Project_ID] uniqueidentifier NULL,
        [Parent_Task_ID] uniqueidentifier NULL,
        [Project_Task_Name] nvarchar(300) NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Project_Task_Due_At] datetimeoffset NULL,
        [Project_Task_Progress] decimal(5,2) NOT NULL,
        [Project_Task_Status] nvarchar(30) NOT NULL,
        [Project_Task_Created_At] datetimeoffset NOT NULL,
        [Project_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Updated_At] datetimeoffset NULL,
        [Project_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Task] PRIMARY KEY ([Project_Task_ID]),
        CONSTRAINT [AK_Project_Task_Company_ID_Project_Task_ID] UNIQUE ([Company_ID], [Project_Task_ID]),
        CONSTRAINT [FK_Project_Task_Project_Company_ID_Project_ID] FOREIGN KEY ([Company_ID], [Project_ID]) REFERENCES [Project].[Project] ([Company_ID], [Project_ID]),
        CONSTRAINT [FK_Project_Task_Project_Task_Company_ID_Parent_Task_ID] FOREIGN KEY ([Company_ID], [Parent_Task_ID]) REFERENCES [Project].[Project_Task] ([Company_ID], [Project_Task_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Task_Dependency] (
        [Project_Task_Dependency_ID] uniqueidentifier NOT NULL,
        [Predecessor_Task_ID] uniqueidentifier NOT NULL,
        [Successor_Task_ID] uniqueidentifier NOT NULL,
        [Project_Task_Dependency_Type] nvarchar(30) NOT NULL,
        [Project_Task_Dependency_Status] nvarchar(30) NOT NULL,
        [Project_Task_Dependency_Created_At] datetimeoffset NOT NULL,
        [Project_Task_Dependency_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Dependency_Updated_At] datetimeoffset NULL,
        [Project_Task_Dependency_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Dependency_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Task_Dependency] PRIMARY KEY ([Project_Task_Dependency_ID]),
        CONSTRAINT [FK_Project_Task_Dependency_Project_Task_Company_ID_Predecessor_Task_ID] FOREIGN KEY ([Company_ID], [Predecessor_Task_ID]) REFERENCES [Project].[Project_Task] ([Company_ID], [Project_Task_ID]),
        CONSTRAINT [FK_Project_Task_Dependency_Project_Task_Company_ID_Successor_Task_ID] FOREIGN KEY ([Company_ID], [Successor_Task_ID]) REFERENCES [Project].[Project_Task] ([Company_ID], [Project_Task_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Project_Task_Update] (
        [Project_Task_Update_ID] uniqueidentifier NOT NULL,
        [Project_Task_ID] uniqueidentifier NOT NULL,
        [Project_Task_Update_Kind] nvarchar(30) NOT NULL,
        [Project_Task_Update_Progress] decimal(5,2) NULL,
        [Project_Task_Update_Note] nvarchar(2000) NULL,
        [Related_Update_ID] uniqueidentifier NULL,
        [Project_Task_Update_Created_At] datetimeoffset NOT NULL,
        [Project_Task_Update_Created_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Update_Updated_At] datetimeoffset NULL,
        [Project_Task_Update_Updated_By_User_ID] uniqueidentifier NULL,
        [Project_Task_Update_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Project_Task_Update] PRIMARY KEY ([Project_Task_Update_ID]),
        CONSTRAINT [AK_Project_Task_Update_Company_ID_Project_Task_Update_ID] UNIQUE ([Company_ID], [Project_Task_Update_ID]),
        CONSTRAINT [FK_Project_Task_Update_Project_Task_Company_ID_Project_Task_ID] FOREIGN KEY ([Company_ID], [Project_Task_ID]) REFERENCES [Project].[Project_Task] ([Company_ID], [Project_Task_ID]),
        CONSTRAINT [FK_Project_Task_Update_Project_Task_Update_Company_ID_Related_Update_ID] FOREIGN KEY ([Company_ID], [Related_Update_ID]) REFERENCES [Project].[Project_Task_Update] ([Company_ID], [Project_Task_Update_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE TABLE [Project].[Timesheet] (
        [Timesheet_ID] uniqueidentifier NOT NULL,
        [Project_Task_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Timesheet_Work_Date] date NOT NULL,
        [Timesheet_Minutes] int NOT NULL,
        [Timesheet_Status] nvarchar(30) NOT NULL,
        [Timesheet_Created_At] datetimeoffset NOT NULL,
        [Timesheet_Created_By_User_ID] uniqueidentifier NULL,
        [Timesheet_Updated_At] datetimeoffset NULL,
        [Timesheet_Updated_By_User_ID] uniqueidentifier NULL,
        [Timesheet_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Timesheet] PRIMARY KEY ([Timesheet_ID]),
        CONSTRAINT [FK_Timesheet_Project_Task_Company_ID_Project_Task_ID] FOREIGN KEY ([Company_ID], [Project_Task_ID]) REFERENCES [Project].[Project_Task] ([Company_ID], [Project_Task_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Project_Company_ID_Project_Code] ON [Project].[Project] ([Company_ID], [Project_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Owner_User_ID] ON [Project].[Project] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Project_Baseline_Company_ID_Project_ID_Project_Baseline_Version_Number] ON [Project].[Project_Baseline] ([Company_ID], [Project_ID], [Project_Baseline_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Labor_Rate_Position_ID] ON [Project].[Project_Labor_Rate] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Labor_Rate_Position_ID_Project_Labor_Rate_Effective_From] ON [Project].[Project_Labor_Rate] ([Position_ID], [Project_Labor_Rate_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Milestone_Company_ID_Project_ID] ON [Project].[Project_Milestone] ([Company_ID], [Project_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Milestone_Document_ID] ON [Project].[Project_Milestone] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Company_ID_Parent_Task_ID] ON [Project].[Project_Task] ([Company_ID], [Parent_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Company_ID_Project_ID] ON [Project].[Project_Task] ([Company_ID], [Project_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Owner_User_ID] ON [Project].[Project_Task] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Dependency_Company_ID_Predecessor_Task_ID] ON [Project].[Project_Task_Dependency] ([Company_ID], [Predecessor_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Dependency_Company_ID_Successor_Task_ID] ON [Project].[Project_Task_Dependency] ([Company_ID], [Successor_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Update_Company_ID_Project_Task_ID] ON [Project].[Project_Task_Update] ([Company_ID], [Project_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Project_Task_Update_Company_ID_Related_Update_ID] ON [Project].[Project_Task_Update] ([Company_ID], [Related_Update_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Timesheet_Company_ID_Project_Task_ID] ON [Project].[Timesheet] ([Company_ID], [Project_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Timesheet_Employee_ID] ON [Project].[Timesheet] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Timesheet_Employee_ID_Timesheet_Work_Date] ON [Project].[Timesheet] ([Employee_ID], [Timesheet_Work_Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112001841_InitialCreate'
)
BEGIN
    INSERT INTO [Project].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112001841_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    DROP INDEX [IX_Project_Labor_Rate_Position_ID_Project_Labor_Rate_Effective_From] ON [Project].[Project_Labor_Rate];
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Project].[Project_Labor_Rate]') AND [c].[name] = N'Project_Labor_Rate_Hourly_Rate');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Project].[Project_Labor_Rate] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Project].[Project_Labor_Rate] ALTER COLUMN [Project_Labor_Rate_Hourly_Rate] decimal(19,4) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Project].[Project_Labor_Rate]') AND [c].[name] = N'Project_Labor_Rate_Currency_Code');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Project].[Project_Labor_Rate] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Project].[Project_Labor_Rate] ALTER COLUMN [Project_Labor_Rate_Currency_Code] char(3) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Project].[Project_Baseline]') AND [c].[name] = N'Project_Baseline_Currency_Code');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Project].[Project_Baseline] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Project].[Project_Baseline] ALTER COLUMN [Project_Baseline_Currency_Code] char(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    DECLARE @var3 nvarchar(max);
    SELECT @var3 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Project].[Project_Baseline]') AND [c].[name] = N'Project_Baseline_Budget_Amount');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Project].[Project_Baseline] DROP CONSTRAINT ' + @var3 + ';');
    ALTER TABLE [Project].[Project_Baseline] ALTER COLUMN [Project_Baseline_Budget_Amount] decimal(19,4) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    CREATE INDEX [IX_Project_Labor_Rate_Company_ID_Position_ID_Project_Labor_Rate_Effective_From] ON [Project].[Project_Labor_Rate] ([Company_ID], [Position_ID], [Project_Labor_Rate_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Project].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075139_AlignExtensionTypes'
)
BEGIN
    INSERT INTO [Project].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112075139_AlignExtensionTypes', N'10.0.14');
END;

COMMIT;
GO

