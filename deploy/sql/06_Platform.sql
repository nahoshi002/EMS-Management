IF OBJECT_ID(N'[Platform].[__EFMigrationsHistory_Workflow]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Platform') IS NULL EXEC(N'CREATE SCHEMA [Platform];');
    CREATE TABLE [Platform].[__EFMigrationsHistory_Workflow] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory_Workflow] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Platform') IS NULL EXEC(N'CREATE SCHEMA [Platform];');
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE TABLE [Platform].[Workflow_Definition] (
        [Workflow_Definition_ID] uniqueidentifier NOT NULL,
        [Workflow_Definition_Code] nvarchar(50) NOT NULL,
        [Workflow_Definition_Name] nvarchar(200) NOT NULL,
        [Workflow_Definition_Resource_Type] nvarchar(100) NOT NULL,
        [Workflow_Definition_Status] nvarchar(30) NOT NULL,
        [Workflow_Definition_Created_At] datetimeoffset NOT NULL,
        [Workflow_Definition_Created_By_User_ID] uniqueidentifier NULL,
        [Workflow_Definition_Updated_At] datetimeoffset NULL,
        [Workflow_Definition_Updated_By_User_ID] uniqueidentifier NULL,
        [Workflow_Definition_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Workflow_Definition] PRIMARY KEY ([Workflow_Definition_ID]),
        CONSTRAINT [AK_Workflow_Definition_Company_ID_Workflow_Definition_ID] UNIQUE ([Company_ID], [Workflow_Definition_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE TABLE [Platform].[Workflow_Version] (
        [Workflow_Version_ID] uniqueidentifier NOT NULL,
        [Workflow_Definition_ID] uniqueidentifier NOT NULL,
        [Workflow_Version_Version_Number] int NOT NULL,
        [Workflow_Version_Definition] nvarchar(max) NOT NULL,
        [Workflow_Version_Effective_From] datetimeoffset NOT NULL,
        [Workflow_Version_Status] nvarchar(30) NOT NULL,
        [Workflow_Version_Created_At] datetimeoffset NOT NULL,
        [Workflow_Version_Created_By_User_ID] uniqueidentifier NULL,
        [Workflow_Version_Updated_At] datetimeoffset NULL,
        [Workflow_Version_Updated_By_User_ID] uniqueidentifier NULL,
        [Workflow_Version_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Workflow_Version] PRIMARY KEY ([Workflow_Version_ID]),
        CONSTRAINT [AK_Workflow_Version_Company_ID_Workflow_Version_ID] UNIQUE ([Company_ID], [Workflow_Version_ID]),
        CONSTRAINT [FK_Workflow_Version_Workflow_Definition_Company_ID_Workflow_Definition_ID] FOREIGN KEY ([Company_ID], [Workflow_Definition_ID]) REFERENCES [Platform].[Workflow_Definition] ([Company_ID], [Workflow_Definition_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE TABLE [Platform].[Workflow_Instance] (
        [Workflow_Instance_ID] uniqueidentifier NOT NULL,
        [Workflow_Version_ID] uniqueidentifier NOT NULL,
        [Workflow_Instance_Resource_Type] nvarchar(100) NOT NULL,
        [Workflow_Instance_Resource_ID] uniqueidentifier NOT NULL,
        [Workflow_Instance_Resource_Version] nvarchar(100) NOT NULL,
        [Workflow_Instance_Status] nvarchar(30) NOT NULL,
        [Workflow_Instance_Created_At] datetimeoffset NOT NULL,
        [Workflow_Instance_Created_By_User_ID] uniqueidentifier NULL,
        [Workflow_Instance_Updated_At] datetimeoffset NULL,
        [Workflow_Instance_Updated_By_User_ID] uniqueidentifier NULL,
        [Workflow_Instance_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Workflow_Instance] PRIMARY KEY ([Workflow_Instance_ID]),
        CONSTRAINT [AK_Workflow_Instance_Company_ID_Workflow_Instance_ID] UNIQUE ([Company_ID], [Workflow_Instance_ID]),
        CONSTRAINT [FK_Workflow_Instance_Workflow_Version_Company_ID_Workflow_Version_ID] FOREIGN KEY ([Company_ID], [Workflow_Version_ID]) REFERENCES [Platform].[Workflow_Version] ([Company_ID], [Workflow_Version_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE TABLE [Platform].[Workflow_Task] (
        [Workflow_Task_ID] uniqueidentifier NOT NULL,
        [Workflow_Instance_ID] uniqueidentifier NOT NULL,
        [Assigned_User_ID] uniqueidentifier NOT NULL,
        [Delegation_ID] uniqueidentifier NULL,
        [Workflow_Task_Step_Code] nvarchar(50) NOT NULL,
        [Workflow_Task_Decision] nvarchar(30) NULL,
        [Workflow_Task_Reason] nvarchar(1000) NULL,
        [Workflow_Task_Decided_At] datetimeoffset NULL,
        [Workflow_Task_Status] nvarchar(30) NOT NULL,
        [Workflow_Task_Created_At] datetimeoffset NOT NULL,
        [Workflow_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Workflow_Task_Updated_At] datetimeoffset NULL,
        [Workflow_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Workflow_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Workflow_Task] PRIMARY KEY ([Workflow_Task_ID]),
        CONSTRAINT [FK_Workflow_Task_Workflow_Instance_Company_ID_Workflow_Instance_ID] FOREIGN KEY ([Company_ID], [Workflow_Instance_ID]) REFERENCES [Platform].[Workflow_Instance] ([Company_ID], [Workflow_Instance_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Workflow_Definition_Company_ID_Workflow_Definition_Code] ON [Platform].[Workflow_Definition] ([Company_ID], [Workflow_Definition_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Instance_Company_ID_Workflow_Version_ID] ON [Platform].[Workflow_Instance] ([Company_ID], [Workflow_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Instance_Workflow_Instance_Resource_Type_Workflow_Instance_Resource_ID] ON [Platform].[Workflow_Instance] ([Workflow_Instance_Resource_Type], [Workflow_Instance_Resource_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_Workflow_Instance_Running_Resource] ON [Platform].[Workflow_Instance] ([Company_ID], [Workflow_Instance_Resource_Type], [Workflow_Instance_Resource_ID]) WHERE [Workflow_Instance_Status] IN (N''Draft'', N''Submitted'', N''In_Review'')');
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Task_Assigned_User_ID] ON [Platform].[Workflow_Task] ([Assigned_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Task_Assigned_User_ID_Workflow_Task_Status] ON [Platform].[Workflow_Task] ([Assigned_User_ID], [Workflow_Task_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Task_Company_ID_Workflow_Instance_ID] ON [Platform].[Workflow_Task] ([Company_ID], [Workflow_Instance_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Workflow_Task_Delegation_ID] ON [Platform].[Workflow_Task] ([Delegation_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Workflow_Version_Company_ID_Workflow_Definition_ID_Workflow_Version_Version_Number] ON [Platform].[Workflow_Version] ([Company_ID], [Workflow_Definition_ID], [Workflow_Version_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111012047_InitialCreate'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261111012047_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    CREATE TABLE [Platform].[Import_Batch] (
        [Import_Batch_ID] uniqueidentifier NOT NULL,
        [Import_Batch_Type] nvarchar(100) NOT NULL,
        [Import_Batch_Source_Hash] char(64) NOT NULL,
        [Import_Batch_Rows_Total] int NOT NULL,
        [Import_Batch_Rows_Accepted] int NOT NULL,
        [Import_Batch_Error_File_Key] nvarchar(500) NULL,
        [Import_Batch_Status] nvarchar(30) NOT NULL,
        [Import_Batch_Created_At] datetimeoffset NOT NULL,
        [Import_Batch_Created_By_User_ID] uniqueidentifier NULL,
        [Import_Batch_Updated_At] datetimeoffset NULL,
        [Import_Batch_Updated_By_User_ID] uniqueidentifier NULL,
        [Import_Batch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Import_Batch] PRIMARY KEY ([Import_Batch_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    CREATE TABLE [Platform].[Integration_Message] (
        [Integration_Message_ID] uniqueidentifier NOT NULL,
        [Integration_Message_System_Code] nvarchar(100) NOT NULL,
        [Integration_Message_External_Event_ID] nvarchar(200) NOT NULL,
        [Integration_Message_Direction] nvarchar(20) NOT NULL,
        [Integration_Message_Payload_Hash] char(64) NOT NULL,
        [Integration_Message_Status] nvarchar(30) NOT NULL,
        [Integration_Message_Retry_Count] int NOT NULL,
        [Integration_Message_Created_At] datetimeoffset NOT NULL,
        [Integration_Message_Created_By_User_ID] uniqueidentifier NULL,
        [Integration_Message_Updated_At] datetimeoffset NULL,
        [Integration_Message_Updated_By_User_ID] uniqueidentifier NULL,
        [Integration_Message_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Integration_Message] PRIMARY KEY ([Integration_Message_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    CREATE INDEX [IX_Import_Batch_Company_ID_Import_Batch_Type_Import_Batch_Source_Hash] ON [Platform].[Import_Batch] ([Company_ID], [Import_Batch_Type], [Import_Batch_Source_Hash]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    CREATE INDEX [IX_Integration_Message_Integration_Message_Status_Integration_Message_System_Code] ON [Platform].[Integration_Message] ([Integration_Message_Status], [Integration_Message_System_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Integration_Message_System_Event] ON [Platform].[Integration_Message] ([Company_ID], [Integration_Message_System_Code], [Integration_Message_External_Event_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261111023232_AddImportAndIntegration'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261111023232_AddImportAndIntegration', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261127183305_SystemSettings'
)
BEGIN
    CREATE TABLE [Platform].[System_Setting] (
        [System_Setting_ID] uniqueidentifier NOT NULL,
        [System_Setting_Key] nvarchar(200) NOT NULL,
        [System_Setting_Value] nvarchar(max) NULL,
        [System_Setting_Is_Secret] bit NOT NULL,
        [System_Setting_Created_At] datetimeoffset NOT NULL,
        [System_Setting_Created_By_User_ID] uniqueidentifier NULL,
        [System_Setting_Updated_At] datetimeoffset NULL,
        [System_Setting_Updated_By_User_ID] uniqueidentifier NULL,
        [System_Setting_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_System_Setting] PRIMARY KEY ([System_Setting_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261127183305_SystemSettings'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261127183305_SystemSettings', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128044629_DigitalSigning'
)
BEGIN
    CREATE TABLE [Platform].[Signing_Request] (
        [Signing_Request_ID] uniqueidentifier NOT NULL,
        [Signing_Request_Source_Type] nvarchar(50) NOT NULL,
        [Signing_Request_Source_ID] uniqueidentifier NULL,
        [Signing_Request_File_Name] nvarchar(300) NOT NULL,
        [Signing_Request_Input_File_Key] nvarchar(500) NOT NULL,
        [Signing_Request_Output_File_Key] nvarchar(500) NULL,
        [Signing_Request_Status] nvarchar(30) NOT NULL,
        [Signing_Request_Display_Code] nvarchar(50) NOT NULL,
        [Signing_Request_Description] nvarchar(500) NULL,
        [Signing_Request_Signer_Protected] nvarchar(1000) NULL,
        [Signing_Request_Signer_Name] nvarchar(300) NULL,
        [Signing_Request_Certificate_Serial] nvarchar(100) NULL,
        [Signing_Request_Provider_Transaction_ID] nvarchar(100) NULL,
        [Signing_Request_Error] nvarchar(1000) NULL,
        [Signing_Request_Expires_At] datetimeoffset NULL,
        [Signing_Request_Completed_At] datetimeoffset NULL,
        [Signing_Request_Created_At] datetimeoffset NOT NULL,
        [Signing_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Signing_Request_Updated_At] datetimeoffset NULL,
        [Signing_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Signing_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Signing_Request] PRIMARY KEY ([Signing_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128044629_DigitalSigning'
)
BEGIN
    CREATE INDEX [IX_Signing_Request_Signing_Request_Source_Type_Signing_Request_Source_ID] ON [Platform].[Signing_Request] ([Signing_Request_Source_Type], [Signing_Request_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128044629_DigitalSigning'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261128044629_DigitalSigning', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128115025_WorkflowPolicy'
)
BEGIN
    CREATE TABLE [Platform].[Workflow_Policy] (
        [Workflow_Policy_ID] uniqueidentifier NOT NULL,
        [Workflow_Policy_Resource_Type] nvarchar(100) NOT NULL,
        [Workflow_Policy_Mode] nvarchar(30) NOT NULL,
        [Workflow_Policy_Max_Levels] int NULL,
        [Workflow_Policy_Created_At] datetimeoffset NOT NULL,
        [Workflow_Policy_Created_By_User_ID] uniqueidentifier NULL,
        [Workflow_Policy_Updated_At] datetimeoffset NULL,
        [Workflow_Policy_Updated_By_User_ID] uniqueidentifier NULL,
        [Workflow_Policy_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Workflow_Policy] PRIMARY KEY ([Workflow_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128115025_WorkflowPolicy'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Workflow_Policy_Company_ID_Workflow_Policy_Resource_Type] ON [Platform].[Workflow_Policy] ([Company_ID], [Workflow_Policy_Resource_Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261128115025_WorkflowPolicy'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261128115025_WorkflowPolicy', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129014545_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_At] ON [Platform].[Workflow_Instance] ([Company_ID], [Workflow_Instance_Created_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129014545_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_By_User_ID] ON [Platform].[Workflow_Instance] ([Company_ID], [Workflow_Instance_Created_By_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129014545_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Signing_Request_Signing_Request_Status_Signing_Request_Expires_At_Signing_Request_Created_At] ON [Platform].[Signing_Request] ([Signing_Request_Status], [Signing_Request_Expires_At], [Signing_Request_Created_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129014545_PerformanceIndexes'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261129014545_PerformanceIndexes', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129155057_Translations'
)
BEGIN
    CREATE TABLE [Platform].[Translation] (
        [Translation_ID] uniqueidentifier NOT NULL,
        [Translation_Language] nvarchar(10) NOT NULL,
        [Translation_Key] nvarchar(400) NOT NULL,
        [Translation_Value] nvarchar(max) NOT NULL,
        [Translation_Created_At] datetimeoffset NOT NULL,
        [Translation_Created_By_User_ID] uniqueidentifier NULL,
        [Translation_Updated_At] datetimeoffset NULL,
        [Translation_Updated_By_User_ID] uniqueidentifier NULL,
        [Translation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Translation] PRIMARY KEY ([Translation_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129155057_Translations'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Translation_Company_ID_Translation_Language_Translation_Key] ON [Platform].[Translation] ([Company_ID], [Translation_Language], [Translation_Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261129155057_Translations'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261129155057_Translations', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261205235722_TranslationValueOptional'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Platform].[Translation]') AND [c].[name] = N'Translation_Value');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Platform].[Translation] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Platform].[Translation] ALTER COLUMN [Translation_Value] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory_Workflow]
    WHERE [MigrationId] = N'20261205235722_TranslationValueOptional'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory_Workflow] ([MigrationId], [ProductVersion])
    VALUES (N'20261205235722_TranslationValueOptional', N'10.0.15');
END;

COMMIT;
GO

