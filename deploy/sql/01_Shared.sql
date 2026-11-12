IF OBJECT_ID(N'[Platform].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Platform') IS NULL EXEC(N'CREATE SCHEMA [Platform];');
    CREATE TABLE [Platform].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Platform') IS NULL EXEC(N'CREATE SCHEMA [Platform];');
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Communication') IS NULL EXEC(N'CREATE SCHEMA [Communication];');
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE TABLE [Platform].[Audit_Log] (
        [Audit_Log_ID] uniqueidentifier NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Actor_User_ID] uniqueidentifier NULL,
        [Audit_Log_Resource_Type] nvarchar(100) NOT NULL,
        [Audit_Log_Resource_ID] uniqueidentifier NULL,
        [Audit_Log_Action] nvarchar(100) NOT NULL,
        [Audit_Log_Before_After] nvarchar(max) NULL,
        [Audit_Log_Correlation_ID] nvarchar(100) NOT NULL,
        [Audit_Log_Occurred_At] datetimeoffset NOT NULL,
        [Audit_Log_Created_At] datetimeoffset NOT NULL,
        [Audit_Log_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Audit_Log] PRIMARY KEY ([Audit_Log_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Outbox_Event] (
        [Outbox_Event_ID] uniqueidentifier NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Outbox_Event_Source_Type] nvarchar(100) NOT NULL,
        [Outbox_Event_Source_ID] uniqueidentifier NOT NULL,
        [Outbox_Event_Deduplication_Key] nvarchar(300) NOT NULL,
        [Outbox_Event_Payload] nvarchar(max) NOT NULL,
        [Outbox_Event_State] nvarchar(30) NOT NULL,
        [Outbox_Event_Next_Attempt_At] datetimeoffset NULL,
        [Outbox_Event_Lease_Until] datetimeoffset NULL,
        [Outbox_Event_Created_At] datetimeoffset NOT NULL,
        [Outbox_Event_Created_By_User_ID] uniqueidentifier NULL,
        [Outbox_Event_Updated_At] datetimeoffset NULL,
        [Outbox_Event_Updated_By_User_ID] uniqueidentifier NULL,
        [Outbox_Event_Row_Version] rowversion NOT NULL,
        CONSTRAINT [PK_Outbox_Event] PRIMARY KEY ([Outbox_Event_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Audit_Log_Audit_Log_Correlation_ID] ON [Platform].[Audit_Log] ([Audit_Log_Correlation_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Audit_Log_Company_ID_Audit_Log_Resource_Type_Audit_Log_Resource_ID] ON [Platform].[Audit_Log] ([Company_ID], [Audit_Log_Resource_Type], [Audit_Log_Resource_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Outbox_Event_Company_ID_Outbox_Event_Deduplication_Key] ON [Communication].[Outbox_Event] ([Company_ID], [Outbox_Event_Deduplication_Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Outbox_Event_Outbox_Event_Source_Type_Outbox_Event_Source_ID] ON [Communication].[Outbox_Event] ([Outbox_Event_Source_Type], [Outbox_Event_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Outbox_Event_Outbox_Event_State_Outbox_Event_Next_Attempt_At] ON [Communication].[Outbox_Event] ([Outbox_Event_State], [Outbox_Event_Next_Attempt_At]) INCLUDE ([Outbox_Event_Lease_Until]);
END;

IF NOT EXISTS (
    SELECT * FROM [Platform].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161157_InitialCreate'
)
BEGIN
    INSERT INTO [Platform].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261110161157_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

