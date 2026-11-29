IF OBJECT_ID(N'[Customer].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Customer') IS NULL EXEC(N'CREATE SCHEMA [Customer];');
    CREATE TABLE [Customer].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Customer') IS NULL EXEC(N'CREATE SCHEMA [Customer];');
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE TABLE [Customer].[Contact] (
        [Contact_ID] uniqueidentifier NOT NULL,
        [Partner_ID] uniqueidentifier NOT NULL,
        [Contact_Name] nvarchar(200) NOT NULL,
        [Contact_Email] nvarchar(320) NULL,
        [Contact_Phone] nvarchar(30) NULL,
        [Contact_Status] nvarchar(30) NOT NULL,
        [Contact_Created_At] datetimeoffset NOT NULL,
        [Contact_Created_By_User_ID] uniqueidentifier NULL,
        [Contact_Updated_At] datetimeoffset NULL,
        [Contact_Updated_By_User_ID] uniqueidentifier NULL,
        [Contact_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Contact] PRIMARY KEY ([Contact_ID]),
        CONSTRAINT [AK_Contact_Company_ID_Contact_ID] UNIQUE ([Company_ID], [Contact_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE TABLE [Customer].[Customer] (
        [Customer_ID] uniqueidentifier NOT NULL,
        [Partner_ID] uniqueidentifier NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Customer_Segment] nvarchar(100) NULL,
        [Customer_Status] nvarchar(30) NOT NULL,
        [Customer_Created_At] datetimeoffset NOT NULL,
        [Customer_Created_By_User_ID] uniqueidentifier NULL,
        [Customer_Updated_At] datetimeoffset NULL,
        [Customer_Updated_By_User_ID] uniqueidentifier NULL,
        [Customer_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Customer] PRIMARY KEY ([Customer_ID]),
        CONSTRAINT [AK_Customer_Company_ID_Customer_ID] UNIQUE ([Company_ID], [Customer_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE TABLE [Customer].[Interaction] (
        [Interaction_ID] uniqueidentifier NOT NULL,
        [Customer_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NULL,
        [Email_Message_ID] uniqueidentifier NULL,
        [Interaction_Type] nvarchar(30) NOT NULL,
        [Interaction_Occurred_At] datetimeoffset NOT NULL,
        [Interaction_Result] nvarchar(max) NULL,
        [Interaction_Created_At] datetimeoffset NOT NULL,
        [Interaction_Created_By_User_ID] uniqueidentifier NULL,
        [Interaction_Updated_At] datetimeoffset NULL,
        [Interaction_Updated_By_User_ID] uniqueidentifier NULL,
        [Interaction_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Interaction] PRIMARY KEY ([Interaction_ID]),
        CONSTRAINT [AK_Interaction_Company_ID_Interaction_ID] UNIQUE ([Company_ID], [Interaction_ID]),
        CONSTRAINT [FK_Interaction_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID]),
        CONSTRAINT [FK_Interaction_Customer_Company_ID_Customer_ID] FOREIGN KEY ([Company_ID], [Customer_ID]) REFERENCES [Customer].[Customer] ([Company_ID], [Customer_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE TABLE [Customer].[Opportunity] (
        [Opportunity_ID] uniqueidentifier NOT NULL,
        [Customer_ID] uniqueidentifier NOT NULL,
        [Opportunity_Name] nvarchar(300) NOT NULL,
        [Opportunity_Stage] nvarchar(50) NOT NULL,
        [Opportunity_Expected_Amount] decimal(19,4) NULL,
        [Opportunity_Probability] decimal(5,2) NULL,
        [Opportunity_Expected_Close_Date] date NULL,
        [Opportunity_Status] nvarchar(30) NOT NULL,
        [Opportunity_Created_At] datetimeoffset NOT NULL,
        [Opportunity_Created_By_User_ID] uniqueidentifier NULL,
        [Opportunity_Updated_At] datetimeoffset NULL,
        [Opportunity_Updated_By_User_ID] uniqueidentifier NULL,
        [Opportunity_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Opportunity] PRIMARY KEY ([Opportunity_ID]),
        CONSTRAINT [FK_Opportunity_Customer_Company_ID_Customer_ID] FOREIGN KEY ([Company_ID], [Customer_ID]) REFERENCES [Customer].[Customer] ([Company_ID], [Customer_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE TABLE [Customer].[Customer_Care_Task] (
        [Customer_Care_Task_ID] uniqueidentifier NOT NULL,
        [Customer_ID] uniqueidentifier NOT NULL,
        [Interaction_ID] uniqueidentifier NULL,
        [Customer_Care_Task_Title] nvarchar(300) NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Customer_Care_Task_Due_At] datetimeoffset NOT NULL,
        [Customer_Care_Task_Status] nvarchar(30) NOT NULL,
        [Result_Interaction_ID] uniqueidentifier NULL,
        [Customer_Care_Task_Created_At] datetimeoffset NOT NULL,
        [Customer_Care_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Customer_Care_Task_Updated_At] datetimeoffset NULL,
        [Customer_Care_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Customer_Care_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Customer_Care_Task] PRIMARY KEY ([Customer_Care_Task_ID]),
        CONSTRAINT [FK_Customer_Care_Task_Customer_Company_ID_Customer_ID] FOREIGN KEY ([Company_ID], [Customer_ID]) REFERENCES [Customer].[Customer] ([Company_ID], [Customer_ID]),
        CONSTRAINT [FK_Customer_Care_Task_Interaction_Company_ID_Interaction_ID] FOREIGN KEY ([Company_ID], [Interaction_ID]) REFERENCES [Customer].[Interaction] ([Company_ID], [Interaction_ID]),
        CONSTRAINT [FK_Customer_Care_Task_Interaction_Company_ID_Result_Interaction_ID] FOREIGN KEY ([Company_ID], [Result_Interaction_ID]) REFERENCES [Customer].[Interaction] ([Company_ID], [Interaction_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Contact_Contact_Email] ON [Customer].[Contact] ([Contact_Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Contact_Partner_ID] ON [Customer].[Contact] ([Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Customer_Company_ID_Partner_ID] ON [Customer].[Customer] ([Company_ID], [Partner_ID]) WHERE [Customer_Status] <> N''Merged''');
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Owner_User_ID] ON [Customer].[Customer] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Partner_ID] ON [Customer].[Customer] ([Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Care_Task_Company_ID_Customer_ID] ON [Customer].[Customer_Care_Task] ([Company_ID], [Customer_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Care_Task_Company_ID_Interaction_ID] ON [Customer].[Customer_Care_Task] ([Company_ID], [Interaction_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Care_Task_Company_ID_Result_Interaction_ID] ON [Customer].[Customer_Care_Task] ([Company_ID], [Result_Interaction_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customer_Care_Task_Owner_User_ID] ON [Customer].[Customer_Care_Task] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Interaction_Company_ID_Contact_ID] ON [Customer].[Interaction] ([Company_ID], [Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Interaction_Company_ID_Customer_ID] ON [Customer].[Interaction] ([Company_ID], [Customer_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Interaction_Company_ID_Email_Message_ID] ON [Customer].[Interaction] ([Company_ID], [Email_Message_ID]) WHERE [Email_Message_ID] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Interaction_Email_Message_ID] ON [Customer].[Interaction] ([Email_Message_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Opportunity_Company_ID_Customer_ID] ON [Customer].[Opportunity] ([Company_ID], [Customer_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112013540_InitialCreate'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112013540_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000035_PortalAccounts'
)
BEGIN
    CREATE TABLE [Customer].[Contact_Portal_Account] (
        [Contact_Portal_Account_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Contact_Portal_Account_Status] nvarchar(30) NOT NULL,
        [Contact_Portal_Account_Note] nvarchar(1000) NULL,
        [Contact_Portal_Account_Created_At] datetimeoffset NOT NULL,
        [Contact_Portal_Account_Created_By_User_ID] uniqueidentifier NULL,
        [Contact_Portal_Account_Updated_At] datetimeoffset NULL,
        [Contact_Portal_Account_Updated_By_User_ID] uniqueidentifier NULL,
        [Contact_Portal_Account_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Contact_Portal_Account] PRIMARY KEY ([Contact_Portal_Account_ID]),
        CONSTRAINT [FK_Contact_Portal_Account_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000035_PortalAccounts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Contact_Portal_Account_Company_ID_Contact_ID] ON [Customer].[Contact_Portal_Account] ([Company_ID], [Contact_ID]) WHERE [Contact_Portal_Account_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000035_PortalAccounts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Contact_Portal_Account_Company_ID_User_ID] ON [Customer].[Contact_Portal_Account] ([Company_ID], [User_ID]) WHERE [Contact_Portal_Account_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000035_PortalAccounts'
)
BEGIN
    CREATE INDEX [IX_Contact_Portal_Account_User_ID] ON [Customer].[Contact_Portal_Account] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114000035_PortalAccounts'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114000035_PortalAccounts', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030718_CareConsents'
)
BEGIN
    CREATE TABLE [Customer].[Contact_Consent] (
        [Contact_Consent_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NOT NULL,
        [Contact_Consent_Channel] nvarchar(30) NOT NULL,
        [Contact_Consent_Status] nvarchar(30) NOT NULL,
        [Contact_Consent_Source] nvarchar(300) NOT NULL,
        [Contact_Consent_Recorded_At] datetimeoffset NOT NULL,
        [Contact_Consent_Created_At] datetimeoffset NOT NULL,
        [Contact_Consent_Created_By_User_ID] uniqueidentifier NULL,
        [Contact_Consent_Updated_At] datetimeoffset NULL,
        [Contact_Consent_Updated_By_User_ID] uniqueidentifier NULL,
        [Contact_Consent_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Contact_Consent] PRIMARY KEY ([Contact_Consent_ID]),
        CONSTRAINT [FK_Contact_Consent_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030718_CareConsents'
)
BEGIN
    CREATE TABLE [Customer].[Contact_Detail] (
        [Contact_Detail_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NOT NULL,
        [Contact_Detail_Birth_Date] date NULL,
        [Contact_Detail_Zalo_User_ID] nvarchar(100) NULL,
        [Contact_Detail_Created_At] datetimeoffset NOT NULL,
        [Contact_Detail_Created_By_User_ID] uniqueidentifier NULL,
        [Contact_Detail_Updated_At] datetimeoffset NULL,
        [Contact_Detail_Updated_By_User_ID] uniqueidentifier NULL,
        [Contact_Detail_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Contact_Detail] PRIMARY KEY ([Contact_Detail_ID]),
        CONSTRAINT [FK_Contact_Detail_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030718_CareConsents'
)
BEGIN
    CREATE INDEX [IX_Contact_Consent_Company_ID_Contact_ID_Contact_Consent_Channel_Contact_Consent_Recorded_At] ON [Customer].[Contact_Consent] ([Company_ID], [Contact_ID], [Contact_Consent_Channel], [Contact_Consent_Recorded_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030718_CareConsents'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Contact_Detail_Company_ID_Contact_ID] ON [Customer].[Contact_Detail] ([Company_ID], [Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030718_CareConsents'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114030718_CareConsents', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE TABLE [Customer].[Customer_Segment_Rule] (
        [Customer_Segment_Rule_ID] uniqueidentifier NOT NULL,
        [Customer_Segment_Rule_Code] nvarchar(30) NOT NULL,
        [Customer_Segment_Rule_Name] nvarchar(200) NOT NULL,
        [Customer_Segment_Rule_Definition] nvarchar(max) NOT NULL,
        [Customer_Segment_Rule_Status] nvarchar(30) NOT NULL,
        [Customer_Segment_Rule_Created_At] datetimeoffset NOT NULL,
        [Customer_Segment_Rule_Created_By_User_ID] uniqueidentifier NULL,
        [Customer_Segment_Rule_Updated_At] datetimeoffset NULL,
        [Customer_Segment_Rule_Updated_By_User_ID] uniqueidentifier NULL,
        [Customer_Segment_Rule_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Customer_Segment_Rule] PRIMARY KEY ([Customer_Segment_Rule_ID]),
        CONSTRAINT [AK_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_ID] UNIQUE ([Company_ID], [Customer_Segment_Rule_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE TABLE [Customer].[Care_Program] (
        [Care_Program_ID] uniqueidentifier NOT NULL,
        [Care_Program_Code] nvarchar(30) NOT NULL,
        [Care_Program_Name] nvarchar(200) NOT NULL,
        [Care_Program_Trigger] nvarchar(30) NOT NULL,
        [Customer_Segment_Rule_ID] uniqueidentifier NULL,
        [Care_Program_Channel] nvarchar(30) NOT NULL,
        [Care_Program_Subject] nvarchar(300) NULL,
        [Care_Program_Message_Template] nvarchar(2000) NOT NULL,
        [Care_Program_Offset_Days] int NOT NULL,
        [Care_Program_Interval_Days] int NULL,
        [Care_Program_Status] nvarchar(30) NOT NULL,
        [Care_Program_Created_At] datetimeoffset NOT NULL,
        [Care_Program_Created_By_User_ID] uniqueidentifier NULL,
        [Care_Program_Updated_At] datetimeoffset NULL,
        [Care_Program_Updated_By_User_ID] uniqueidentifier NULL,
        [Care_Program_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Care_Program] PRIMARY KEY ([Care_Program_ID]),
        CONSTRAINT [AK_Care_Program_Company_ID_Care_Program_ID] UNIQUE ([Company_ID], [Care_Program_ID]),
        CONSTRAINT [FK_Care_Program_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_ID] FOREIGN KEY ([Company_ID], [Customer_Segment_Rule_ID]) REFERENCES [Customer].[Customer_Segment_Rule] ([Company_ID], [Customer_Segment_Rule_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE TABLE [Customer].[Care_Program_Run] (
        [Care_Program_Run_ID] uniqueidentifier NOT NULL,
        [Care_Program_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NOT NULL,
        [Care_Program_Run_Key] nvarchar(100) NOT NULL,
        [Care_Program_Run_Due_On] date NOT NULL,
        [Care_Program_Run_Outcome] nvarchar(30) NOT NULL,
        [Care_Program_Run_Detail] nvarchar(500) NULL,
        [Care_Program_Run_Created_At] datetimeoffset NOT NULL,
        [Care_Program_Run_Created_By_User_ID] uniqueidentifier NULL,
        [Care_Program_Run_Updated_At] datetimeoffset NULL,
        [Care_Program_Run_Updated_By_User_ID] uniqueidentifier NULL,
        [Care_Program_Run_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Care_Program_Run] PRIMARY KEY ([Care_Program_Run_ID]),
        CONSTRAINT [FK_Care_Program_Run_Care_Program_Company_ID_Care_Program_ID] FOREIGN KEY ([Company_ID], [Care_Program_ID]) REFERENCES [Customer].[Care_Program] ([Company_ID], [Care_Program_ID]),
        CONSTRAINT [FK_Care_Program_Run_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Care_Program_Company_ID_Care_Program_Code] ON [Customer].[Care_Program] ([Company_ID], [Care_Program_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE INDEX [IX_Care_Program_Company_ID_Customer_Segment_Rule_ID] ON [Customer].[Care_Program] ([Company_ID], [Customer_Segment_Rule_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Care_Program_Run_Company_ID_Care_Program_ID_Contact_ID_Care_Program_Run_Key] ON [Customer].[Care_Program_Run] ([Company_ID], [Care_Program_ID], [Contact_ID], [Care_Program_Run_Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE INDEX [IX_Care_Program_Run_Company_ID_Care_Program_Run_Outcome_Care_Program_Run_Due_On] ON [Customer].[Care_Program_Run] ([Company_ID], [Care_Program_Run_Outcome], [Care_Program_Run_Due_On]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE INDEX [IX_Care_Program_Run_Company_ID_Contact_ID] ON [Customer].[Care_Program_Run] ([Company_ID], [Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_Code] ON [Customer].[Customer_Segment_Rule] ([Company_ID], [Customer_Segment_Rule_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114045312_CarePrograms'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114045312_CarePrograms', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    ALTER TABLE [Customer].[Care_Program_Run] ADD CONSTRAINT [AK_Care_Program_Run_Company_ID_Care_Program_Run_ID] UNIQUE ([Company_ID], [Care_Program_Run_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE TABLE [Customer].[Survey_Invitation] (
        [Survey_Invitation_ID] uniqueidentifier NOT NULL,
        [Customer_ID] uniqueidentifier NOT NULL,
        [Contact_ID] uniqueidentifier NOT NULL,
        [Care_Program_Run_ID] uniqueidentifier NULL,
        [Survey_Invitation_Token_Hash] nvarchar(64) NOT NULL,
        [Survey_Invitation_Expires_At] datetimeoffset NOT NULL,
        [Survey_Invitation_Status] nvarchar(30) NOT NULL,
        [Survey_Invitation_Score] int NULL,
        [Survey_Invitation_Comment] nvarchar(2000) NULL,
        [Survey_Invitation_Answered_At] datetimeoffset NULL,
        [Interaction_ID] uniqueidentifier NULL,
        [Survey_Invitation_Created_At] datetimeoffset NOT NULL,
        [Survey_Invitation_Created_By_User_ID] uniqueidentifier NULL,
        [Survey_Invitation_Updated_At] datetimeoffset NULL,
        [Survey_Invitation_Updated_By_User_ID] uniqueidentifier NULL,
        [Survey_Invitation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Survey_Invitation] PRIMARY KEY ([Survey_Invitation_ID]),
        CONSTRAINT [FK_Survey_Invitation_Care_Program_Run_Company_ID_Care_Program_Run_ID] FOREIGN KEY ([Company_ID], [Care_Program_Run_ID]) REFERENCES [Customer].[Care_Program_Run] ([Company_ID], [Care_Program_Run_ID]),
        CONSTRAINT [FK_Survey_Invitation_Contact_Company_ID_Contact_ID] FOREIGN KEY ([Company_ID], [Contact_ID]) REFERENCES [Customer].[Contact] ([Company_ID], [Contact_ID]),
        CONSTRAINT [FK_Survey_Invitation_Customer_Company_ID_Customer_ID] FOREIGN KEY ([Company_ID], [Customer_ID]) REFERENCES [Customer].[Customer] ([Company_ID], [Customer_ID]),
        CONSTRAINT [FK_Survey_Invitation_Interaction_Company_ID_Interaction_ID] FOREIGN KEY ([Company_ID], [Interaction_ID]) REFERENCES [Customer].[Interaction] ([Company_ID], [Interaction_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE INDEX [IX_Survey_Invitation_Company_ID_Care_Program_Run_ID] ON [Customer].[Survey_Invitation] ([Company_ID], [Care_Program_Run_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE INDEX [IX_Survey_Invitation_Company_ID_Contact_ID] ON [Customer].[Survey_Invitation] ([Company_ID], [Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE INDEX [IX_Survey_Invitation_Company_ID_Customer_ID] ON [Customer].[Survey_Invitation] ([Company_ID], [Customer_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE INDEX [IX_Survey_Invitation_Company_ID_Interaction_ID] ON [Customer].[Survey_Invitation] ([Company_ID], [Interaction_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE INDEX [IX_Survey_Invitation_Company_ID_Survey_Invitation_Created_At] ON [Customer].[Survey_Invitation] ([Company_ID], [Survey_Invitation_Created_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Survey_Invitation_Survey_Invitation_Token_Hash] ON [Customer].[Survey_Invitation] ([Survey_Invitation_Token_Hash]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114052552_SurveyInvitations'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114052552_SurveyInvitations', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010711_CareProgramZaloTemplate'
)
BEGIN
    ALTER TABLE [Customer].[Care_Program] ADD [Care_Program_Zalo_Template_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010711_CareProgramZaloTemplate'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123010711_CareProgramZaloTemplate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014624_PerformanceIndexes'
)
BEGIN
    CREATE INDEX [IX_Customer_Care_Task_Company_ID_Customer_Care_Task_Status_Customer_Care_Task_Due_At] ON [Customer].[Customer_Care_Task] ([Company_ID], [Customer_Care_Task_Status], [Customer_Care_Task_Due_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Customer].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129014624_PerformanceIndexes'
)
BEGIN
    INSERT INTO [Customer].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129014624_PerformanceIndexes', N'10.0.15');
END;

COMMIT;
GO

