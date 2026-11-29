IF OBJECT_ID(N'[Service].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Service') IS NULL EXEC(N'CREATE SCHEMA [Service];');
    CREATE TABLE [Service].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Service') IS NULL EXEC(N'CREATE SCHEMA [Service];');
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[SLA_Policy] (
        [SLA_Policy_ID] uniqueidentifier NOT NULL,
        [SLA_Policy_Code] nvarchar(30) NOT NULL,
        [SLA_Policy_Version_Number] int NOT NULL,
        [SLA_Policy_Response_Minutes] int NOT NULL,
        [SLA_Policy_Resolution_Minutes] int NOT NULL,
        [SLA_Policy_Calendar_Definition] nvarchar(max) NOT NULL,
        [SLA_Policy_Pause_States] nvarchar(max) NOT NULL,
        [SLA_Policy_Created_At] datetimeoffset NOT NULL,
        [SLA_Policy_Created_By_User_ID] uniqueidentifier NULL,
        [SLA_Policy_Updated_At] datetimeoffset NULL,
        [SLA_Policy_Updated_By_User_ID] uniqueidentifier NULL,
        [SLA_Policy_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_SLA_Policy] PRIMARY KEY ([SLA_Policy_ID]),
        CONSTRAINT [AK_SLA_Policy_Company_ID_SLA_Policy_ID] UNIQUE ([Company_ID], [SLA_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[Case] (
        [Case_ID] uniqueidentifier NOT NULL,
        [Customer_ID] uniqueidentifier NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Case_Number] nvarchar(50) NOT NULL,
        [Case_Type] nvarchar(50) NOT NULL,
        [Case_Priority] nvarchar(30) NOT NULL,
        [Owner_User_ID] uniqueidentifier NULL,
        [Case_Classification] nvarchar(30) NOT NULL,
        [Case_Status] nvarchar(30) NOT NULL,
        [SLA_Policy_ID] uniqueidentifier NULL,
        [Case_Created_At] datetimeoffset NOT NULL,
        [Case_Created_By_User_ID] uniqueidentifier NULL,
        [Case_Updated_At] datetimeoffset NULL,
        [Case_Updated_By_User_ID] uniqueidentifier NULL,
        [Case_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Case] PRIMARY KEY ([Case_ID]),
        CONSTRAINT [AK_Case_Company_ID_Case_ID] UNIQUE ([Company_ID], [Case_ID]),
        CONSTRAINT [FK_Case_SLA_Policy_Company_ID_SLA_Policy_ID] FOREIGN KEY ([Company_ID], [SLA_Policy_ID]) REFERENCES [Service].[SLA_Policy] ([Company_ID], [SLA_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[SLA_Policy_State] (
        [SLA_Policy_State_ID] uniqueidentifier NOT NULL,
        [SLA_Policy_ID] uniqueidentifier NOT NULL,
        [SLA_Policy_State_Status] nvarchar(30) NOT NULL,
        [SLA_Policy_State_Approved_At] datetimeoffset NULL,
        [SLA_Policy_State_Created_At] datetimeoffset NOT NULL,
        [SLA_Policy_State_Created_By_User_ID] uniqueidentifier NULL,
        [SLA_Policy_State_Updated_At] datetimeoffset NULL,
        [SLA_Policy_State_Updated_By_User_ID] uniqueidentifier NULL,
        [SLA_Policy_State_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_SLA_Policy_State] PRIMARY KEY ([SLA_Policy_State_ID]),
        CONSTRAINT [FK_SLA_Policy_State_SLA_Policy_Company_ID_SLA_Policy_ID] FOREIGN KEY ([Company_ID], [SLA_Policy_ID]) REFERENCES [Service].[SLA_Policy] ([Company_ID], [SLA_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[Case_Activity] (
        [Case_Activity_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [Case_Activity_Type] nvarchar(50) NOT NULL,
        [Case_Activity_Visibility] nvarchar(30) NOT NULL,
        [Case_Activity_Content] nvarchar(max) NOT NULL,
        [Case_Activity_Occurred_At] datetimeoffset NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Case_Activity_Created_At] datetimeoffset NOT NULL,
        [Case_Activity_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Case_Activity] PRIMARY KEY ([Case_Activity_ID]),
        CONSTRAINT [FK_Case_Activity_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[Case_Feedback] (
        [Case_Feedback_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [Case_Feedback_Cause_Category] nvarchar(50) NULL,
        [Case_Feedback_Satisfaction] int NULL,
        [Case_Feedback_Note] nvarchar(2000) NULL,
        [Case_Feedback_Created_At] datetimeoffset NOT NULL,
        [Case_Feedback_Created_By_User_ID] uniqueidentifier NULL,
        [Case_Feedback_Updated_At] datetimeoffset NULL,
        [Case_Feedback_Updated_By_User_ID] uniqueidentifier NULL,
        [Case_Feedback_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Case_Feedback] PRIMARY KEY ([Case_Feedback_ID]),
        CONSTRAINT [FK_Case_Feedback_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[Case_Link] (
        [Case_Link_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [Case_Link_Source_Type] nvarchar(80) NOT NULL,
        [Case_Link_Source_ID] uniqueidentifier NOT NULL,
        [Case_Link_Role] nvarchar(30) NOT NULL,
        [Case_Link_Status] nvarchar(30) NOT NULL,
        [Case_Link_Created_At] datetimeoffset NOT NULL,
        [Case_Link_Created_By_User_ID] uniqueidentifier NULL,
        [Case_Link_Updated_At] datetimeoffset NULL,
        [Case_Link_Updated_By_User_ID] uniqueidentifier NULL,
        [Case_Link_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Case_Link] PRIMARY KEY ([Case_Link_ID]),
        CONSTRAINT [FK_Case_Link_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[Case_Participant] (
        [Case_Participant_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Case_Participant_Role] nvarchar(30) NOT NULL,
        [Case_Participant_Status] nvarchar(30) NOT NULL,
        [Case_Participant_Created_At] datetimeoffset NOT NULL,
        [Case_Participant_Created_By_User_ID] uniqueidentifier NULL,
        [Case_Participant_Updated_At] datetimeoffset NULL,
        [Case_Participant_Updated_By_User_ID] uniqueidentifier NULL,
        [Case_Participant_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Case_Participant] PRIMARY KEY ([Case_Participant_ID]),
        CONSTRAINT [FK_Case_Participant_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE TABLE [Service].[SLA_Event] (
        [SLA_Event_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [SLA_Policy_ID] uniqueidentifier NOT NULL,
        [SLA_Event_Type] nvarchar(50) NOT NULL,
        [SLA_Event_Occurred_At] datetimeoffset NOT NULL,
        [SLA_Event_Reason] nvarchar(1000) NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [SLA_Event_Created_At] datetimeoffset NOT NULL,
        [SLA_Event_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_SLA_Event] PRIMARY KEY ([SLA_Event_ID]),
        CONSTRAINT [FK_SLA_Event_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID]),
        CONSTRAINT [FK_SLA_Event_SLA_Policy_Company_ID_SLA_Policy_ID] FOREIGN KEY ([Company_ID], [SLA_Policy_ID]) REFERENCES [Service].[SLA_Policy] ([Company_ID], [SLA_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Case_Company_ID_Case_Number] ON [Service].[Case] ([Company_ID], [Case_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Company_ID_SLA_Policy_ID] ON [Service].[Case] ([Company_ID], [SLA_Policy_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Customer_ID] ON [Service].[Case] ([Customer_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Employee_ID] ON [Service].[Case] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Owner_User_ID] ON [Service].[Case] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Activity_Company_ID_Case_ID] ON [Service].[Case_Activity] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Feedback_Company_ID_Case_ID] ON [Service].[Case_Feedback] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Link_Case_Link_Source_Type_Case_Link_Source_ID] ON [Service].[Case_Link] ([Case_Link_Source_Type], [Case_Link_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Link_Company_ID_Case_ID] ON [Service].[Case_Link] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Participant_Company_ID_Case_ID] ON [Service].[Case_Participant] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Case_Participant_User_ID] ON [Service].[Case_Participant] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SLA_Event_Company_ID_Case_ID] ON [Service].[SLA_Event] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SLA_Event_Company_ID_SLA_Policy_ID] ON [Service].[SLA_Event] ([Company_ID], [SLA_Policy_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_SLA_Policy_Company_ID_SLA_Policy_Code_SLA_Policy_Version_Number] ON [Service].[SLA_Policy] ([Company_ID], [SLA_Policy_Code], [SLA_Policy_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_SLA_Policy_State_Company_ID_SLA_Policy_ID] ON [Service].[SLA_Policy_State] ([Company_ID], [SLA_Policy_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112024534_InitialCreate'
)
BEGIN
    INSERT INTO [Service].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112024534_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000042_CaseAttachments'
)
BEGIN
    CREATE TABLE [Service].[Case_Attachment] (
        [Case_Attachment_ID] uniqueidentifier NOT NULL,
        [Case_ID] uniqueidentifier NOT NULL,
        [Document_Version_ID] uniqueidentifier NOT NULL,
        [Case_Attachment_File_Name] nvarchar(260) NOT NULL,
        [Case_Attachment_Visibility] nvarchar(30) NOT NULL,
        [Case_Attachment_Origin] nvarchar(30) NOT NULL,
        [Case_Attachment_Created_At] datetimeoffset NOT NULL,
        [Case_Attachment_Created_By_User_ID] uniqueidentifier NULL,
        [Case_Attachment_Updated_At] datetimeoffset NULL,
        [Case_Attachment_Updated_By_User_ID] uniqueidentifier NULL,
        [Case_Attachment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Case_Attachment] PRIMARY KEY ([Case_Attachment_ID]),
        CONSTRAINT [FK_Case_Attachment_Case_Company_ID_Case_ID] FOREIGN KEY ([Company_ID], [Case_ID]) REFERENCES [Service].[Case] ([Company_ID], [Case_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000042_CaseAttachments'
)
BEGIN
    CREATE INDEX [IX_Case_Attachment_Company_ID_Case_ID] ON [Service].[Case_Attachment] ([Company_ID], [Case_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000042_CaseAttachments'
)
BEGIN
    CREATE INDEX [IX_Case_Attachment_Document_Version_ID] ON [Service].[Case_Attachment] ([Document_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000042_CaseAttachments'
)
BEGIN
    INSERT INTO [Service].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114000042_CaseAttachments', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014604_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Case_Company_ID_Case_Status] ON [Service].[Case] ([Company_ID], [Case_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Service].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014604_PerformanceIndexes'
)
BEGIN
    INSERT INTO [Service].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129014604_PerformanceIndexes', N'10.0.15');
END;

COMMIT;
GO

