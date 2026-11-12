IF OBJECT_ID(N'[Risk].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Risk') IS NULL EXEC(N'CREATE SCHEMA [Risk];');
    CREATE TABLE [Risk].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Risk') IS NULL EXEC(N'CREATE SCHEMA [Risk];');
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Incident] (
        [Incident_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NULL,
        [Case_ID] uniqueidentifier NULL,
        [Incident_Occurred_At] datetimeoffset NOT NULL,
        [Incident_Description] nvarchar(max) NOT NULL,
        [Incident_Root_Cause] nvarchar(max) NULL,
        [Incident_Status] nvarchar(30) NOT NULL,
        [Incident_Created_At] datetimeoffset NOT NULL,
        [Incident_Created_By_User_ID] uniqueidentifier NULL,
        [Incident_Updated_At] datetimeoffset NULL,
        [Incident_Updated_By_User_ID] uniqueidentifier NULL,
        [Incident_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Incident] PRIMARY KEY ([Incident_ID]),
        CONSTRAINT [AK_Incident_Company_ID_Incident_ID] UNIQUE ([Company_ID], [Incident_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Risk] (
        [Risk_ID] uniqueidentifier NOT NULL,
        [Risk_Code] nvarchar(30) NOT NULL,
        [Risk_Name] nvarchar(300) NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Risk_Context] nvarchar(max) NOT NULL,
        [Risk_Status] nvarchar(30) NOT NULL,
        [Risk_Created_At] datetimeoffset NOT NULL,
        [Risk_Created_By_User_ID] uniqueidentifier NULL,
        [Risk_Updated_At] datetimeoffset NULL,
        [Risk_Updated_By_User_ID] uniqueidentifier NULL,
        [Risk_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Risk] PRIMARY KEY ([Risk_ID]),
        CONSTRAINT [AK_Risk_Company_ID_Risk_ID] UNIQUE ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Corrective_Action] (
        [Corrective_Action_ID] uniqueidentifier NOT NULL,
        [Risk_ID] uniqueidentifier NULL,
        [Incident_ID] uniqueidentifier NULL,
        [Project_Task_ID] uniqueidentifier NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Corrective_Action_Due_Date] date NOT NULL,
        [Corrective_Action_Effectiveness_Result] nvarchar(max) NULL,
        [Corrective_Action_Status] nvarchar(30) NOT NULL,
        [Corrective_Action_Created_At] datetimeoffset NOT NULL,
        [Corrective_Action_Created_By_User_ID] uniqueidentifier NULL,
        [Corrective_Action_Updated_At] datetimeoffset NULL,
        [Corrective_Action_Updated_By_User_ID] uniqueidentifier NULL,
        [Corrective_Action_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Corrective_Action] PRIMARY KEY ([Corrective_Action_ID]),
        CONSTRAINT [AK_Corrective_Action_Company_ID_Corrective_Action_ID] UNIQUE ([Company_ID], [Corrective_Action_ID]),
        CONSTRAINT [FK_Corrective_Action_Incident_Company_ID_Incident_ID] FOREIGN KEY ([Company_ID], [Incident_ID]) REFERENCES [Risk].[Incident] ([Company_ID], [Incident_ID]),
        CONSTRAINT [FK_Corrective_Action_Risk_Company_ID_Risk_ID] FOREIGN KEY ([Company_ID], [Risk_ID]) REFERENCES [Risk].[Risk] ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Risk_Assessment] (
        [Risk_Assessment_ID] uniqueidentifier NOT NULL,
        [Risk_ID] uniqueidentifier NOT NULL,
        [Risk_Assessment_Criteria_Version] nvarchar(50) NOT NULL,
        [Risk_Assessment_Likelihood] int NOT NULL,
        [Risk_Assessment_Impact] int NOT NULL,
        [Risk_Assessment_Residual_Level] nvarchar(50) NULL,
        [Risk_Assessment_Assessed_At] datetimeoffset NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Risk_Assessment_Created_At] datetimeoffset NOT NULL,
        [Risk_Assessment_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Risk_Assessment] PRIMARY KEY ([Risk_Assessment_ID]),
        CONSTRAINT [AK_Risk_Assessment_Company_ID_Risk_Assessment_ID] UNIQUE ([Company_ID], [Risk_Assessment_ID]),
        CONSTRAINT [FK_Risk_Assessment_Risk_Company_ID_Risk_ID] FOREIGN KEY ([Company_ID], [Risk_ID]) REFERENCES [Risk].[Risk] ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Risk_Incident] (
        [Risk_Incident_ID] uniqueidentifier NOT NULL,
        [Risk_ID] uniqueidentifier NOT NULL,
        [Incident_ID] uniqueidentifier NOT NULL,
        [Risk_Incident_Status] nvarchar(30) NOT NULL,
        [Risk_Incident_Created_At] datetimeoffset NOT NULL,
        [Risk_Incident_Created_By_User_ID] uniqueidentifier NULL,
        [Risk_Incident_Updated_At] datetimeoffset NULL,
        [Risk_Incident_Updated_By_User_ID] uniqueidentifier NULL,
        [Risk_Incident_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Risk_Incident] PRIMARY KEY ([Risk_Incident_ID]),
        CONSTRAINT [FK_Risk_Incident_Incident_Company_ID_Incident_ID] FOREIGN KEY ([Company_ID], [Incident_ID]) REFERENCES [Risk].[Incident] ([Company_ID], [Incident_ID]),
        CONSTRAINT [FK_Risk_Incident_Risk_Company_ID_Risk_ID] FOREIGN KEY ([Company_ID], [Risk_ID]) REFERENCES [Risk].[Risk] ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Risk_Link] (
        [Risk_Link_ID] uniqueidentifier NOT NULL,
        [Risk_ID] uniqueidentifier NOT NULL,
        [Risk_Link_Source_Type] nvarchar(80) NOT NULL,
        [Risk_Link_Source_ID] uniqueidentifier NOT NULL,
        [Risk_Link_Status] nvarchar(30) NOT NULL,
        [Risk_Link_Created_At] datetimeoffset NOT NULL,
        [Risk_Link_Created_By_User_ID] uniqueidentifier NULL,
        [Risk_Link_Updated_At] datetimeoffset NULL,
        [Risk_Link_Updated_By_User_ID] uniqueidentifier NULL,
        [Risk_Link_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Risk_Link] PRIMARY KEY ([Risk_Link_ID]),
        CONSTRAINT [FK_Risk_Link_Risk_Company_ID_Risk_ID] FOREIGN KEY ([Company_ID], [Risk_ID]) REFERENCES [Risk].[Risk] ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Risk_Review] (
        [Risk_Review_ID] uniqueidentifier NOT NULL,
        [Risk_ID] uniqueidentifier NOT NULL,
        [Risk_Assessment_ID] uniqueidentifier NOT NULL,
        [Risk_Review_Decision] nvarchar(30) NOT NULL,
        [Risk_Review_Note] nvarchar(2000) NULL,
        [Risk_Review_Next_Review_Date] date NULL,
        [Risk_Review_Status] nvarchar(30) NOT NULL,
        [Risk_Review_Decided_At] datetimeoffset NULL,
        [Risk_Review_Created_At] datetimeoffset NOT NULL,
        [Risk_Review_Created_By_User_ID] uniqueidentifier NULL,
        [Risk_Review_Updated_At] datetimeoffset NULL,
        [Risk_Review_Updated_By_User_ID] uniqueidentifier NULL,
        [Risk_Review_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Risk_Review] PRIMARY KEY ([Risk_Review_ID]),
        CONSTRAINT [AK_Risk_Review_Company_ID_Risk_Review_ID] UNIQUE ([Company_ID], [Risk_Review_ID]),
        CONSTRAINT [FK_Risk_Review_Risk_Assessment_Company_ID_Risk_Assessment_ID] FOREIGN KEY ([Company_ID], [Risk_Assessment_ID]) REFERENCES [Risk].[Risk_Assessment] ([Company_ID], [Risk_Assessment_ID]),
        CONSTRAINT [FK_Risk_Review_Risk_Company_ID_Risk_ID] FOREIGN KEY ([Company_ID], [Risk_ID]) REFERENCES [Risk].[Risk] ([Company_ID], [Risk_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE TABLE [Risk].[Corrective_Action_Detail] (
        [Corrective_Action_Detail_ID] uniqueidentifier NOT NULL,
        [Corrective_Action_ID] uniqueidentifier NOT NULL,
        [Risk_Review_ID] uniqueidentifier NULL,
        [Corrective_Action_Detail_Title] nvarchar(300) NOT NULL,
        [Corrective_Action_Detail_Description] nvarchar(max) NOT NULL,
        [Corrective_Action_Detail_Estimated_Cost] decimal(18,2) NULL,
        [Corrective_Action_Detail_Actual_Cost] decimal(18,2) NULL,
        [Corrective_Action_Detail_Currency_Code] nvarchar(3) NULL,
        [Corrective_Action_Detail_Completion_Note] nvarchar(2000) NULL,
        [Corrective_Action_Detail_Created_At] datetimeoffset NOT NULL,
        [Corrective_Action_Detail_Created_By_User_ID] uniqueidentifier NULL,
        [Corrective_Action_Detail_Updated_At] datetimeoffset NULL,
        [Corrective_Action_Detail_Updated_By_User_ID] uniqueidentifier NULL,
        [Corrective_Action_Detail_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Corrective_Action_Detail] PRIMARY KEY ([Corrective_Action_Detail_ID]),
        CONSTRAINT [FK_Corrective_Action_Detail_Corrective_Action_Company_ID_Corrective_Action_ID] FOREIGN KEY ([Company_ID], [Corrective_Action_ID]) REFERENCES [Risk].[Corrective_Action] ([Company_ID], [Corrective_Action_ID]),
        CONSTRAINT [FK_Corrective_Action_Detail_Risk_Review_Company_ID_Risk_Review_ID] FOREIGN KEY ([Company_ID], [Risk_Review_ID]) REFERENCES [Risk].[Risk_Review] ([Company_ID], [Risk_Review_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Corrective_Action_Company_ID_Incident_ID] ON [Risk].[Corrective_Action] ([Company_ID], [Incident_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Corrective_Action_Company_ID_Risk_ID] ON [Risk].[Corrective_Action] ([Company_ID], [Risk_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Corrective_Action_Owner_User_ID] ON [Risk].[Corrective_Action] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Corrective_Action_Project_Task_ID] ON [Risk].[Corrective_Action] ([Project_Task_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Corrective_Action_Detail_Company_ID_Corrective_Action_ID] ON [Risk].[Corrective_Action_Detail] ([Company_ID], [Corrective_Action_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Corrective_Action_Detail_Company_ID_Risk_Review_ID] ON [Risk].[Corrective_Action_Detail] ([Company_ID], [Risk_Review_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Incident_Case_ID] ON [Risk].[Incident] ([Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Incident_Equipment_ID] ON [Risk].[Incident] ([Equipment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Risk_Company_ID_Risk_Code] ON [Risk].[Risk] ([Company_ID], [Risk_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Owner_User_ID] ON [Risk].[Risk] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Assessment_Company_ID_Risk_ID] ON [Risk].[Risk_Assessment] ([Company_ID], [Risk_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Incident_Company_ID_Incident_ID] ON [Risk].[Risk_Incident] ([Company_ID], [Incident_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Incident_Company_ID_Risk_ID] ON [Risk].[Risk_Incident] ([Company_ID], [Risk_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Link_Company_ID_Risk_ID] ON [Risk].[Risk_Link] ([Company_ID], [Risk_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Link_Risk_Link_Source_Type_Risk_Link_Source_ID] ON [Risk].[Risk_Link] ([Risk_Link_Source_Type], [Risk_Link_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Review_Company_ID_Risk_Assessment_ID] ON [Risk].[Risk_Review] ([Company_ID], [Risk_Assessment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Risk_Review_Company_ID_Risk_ID] ON [Risk].[Risk_Review] ([Company_ID], [Risk_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112072511_InitialCreate'
)
BEGIN
    INSERT INTO [Risk].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112072511_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075202_AlignExtensionTypes'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Risk].[Corrective_Action_Detail]') AND [c].[name] = N'Corrective_Action_Detail_Estimated_Cost');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Risk].[Corrective_Action_Detail] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Risk].[Corrective_Action_Detail] ALTER COLUMN [Corrective_Action_Detail_Estimated_Cost] decimal(19,4) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075202_AlignExtensionTypes'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Risk].[Corrective_Action_Detail]') AND [c].[name] = N'Corrective_Action_Detail_Currency_Code');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Risk].[Corrective_Action_Detail] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Risk].[Corrective_Action_Detail] ALTER COLUMN [Corrective_Action_Detail_Currency_Code] char(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075202_AlignExtensionTypes'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Risk].[Corrective_Action_Detail]') AND [c].[name] = N'Corrective_Action_Detail_Actual_Cost');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Risk].[Corrective_Action_Detail] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Risk].[Corrective_Action_Detail] ALTER COLUMN [Corrective_Action_Detail_Actual_Cost] decimal(19,4) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Risk].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112075202_AlignExtensionTypes'
)
BEGIN
    INSERT INTO [Risk].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112075202_AlignExtensionTypes', N'10.0.14');
END;

COMMIT;
GO

