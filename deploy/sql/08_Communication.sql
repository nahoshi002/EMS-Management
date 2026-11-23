IF OBJECT_ID(N'[Communication].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Communication') IS NULL EXEC(N'CREATE SCHEMA [Communication];');
    CREATE TABLE [Communication].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Communication') IS NULL EXEC(N'CREATE SCHEMA [Communication];');
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Template] (
        [Email_Template_ID] uniqueidentifier NOT NULL,
        [Email_Template_Code] nvarchar(50) NOT NULL,
        [Email_Template_Name] nvarchar(200) NOT NULL,
        [Email_Template_Module_Code] nvarchar(30) NOT NULL,
        [Email_Template_Status] nvarchar(30) NOT NULL,
        [Email_Template_Created_At] datetimeoffset NOT NULL,
        [Email_Template_Created_By_User_ID] uniqueidentifier NULL,
        [Email_Template_Updated_At] datetimeoffset NULL,
        [Email_Template_Updated_By_User_ID] uniqueidentifier NULL,
        [Email_Template_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Email_Template] PRIMARY KEY ([Email_Template_ID]),
        CONSTRAINT [AK_Email_Template_Company_ID_Email_Template_ID] UNIQUE ([Company_ID], [Email_Template_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Notification] (
        [Notification_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Notification_Source_Type] nvarchar(100) NOT NULL,
        [Notification_Source_ID] uniqueidentifier NOT NULL,
        [Notification_Title] nvarchar(300) NOT NULL,
        [Notification_Read_At] datetimeoffset NULL,
        [Notification_Deduplication_Key] nvarchar(300) NOT NULL,
        [Notification_Created_At] datetimeoffset NOT NULL,
        [Notification_Created_By_User_ID] uniqueidentifier NULL,
        [Notification_Updated_At] datetimeoffset NULL,
        [Notification_Updated_By_User_ID] uniqueidentifier NULL,
        [Notification_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Notification] PRIMARY KEY ([Notification_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Template_Version] (
        [Email_Template_Version_ID] uniqueidentifier NOT NULL,
        [Email_Template_ID] uniqueidentifier NOT NULL,
        [Email_Template_Version_Version_Number] int NOT NULL,
        [Email_Template_Version_Subject] nvarchar(500) NOT NULL,
        [Email_Template_Version_Body] nvarchar(max) NOT NULL,
        [Email_Template_Version_Allowed_Variables] nvarchar(max) NOT NULL,
        [Email_Template_Version_Status] nvarchar(30) NOT NULL,
        [Email_Template_Version_Created_At] datetimeoffset NOT NULL,
        [Email_Template_Version_Created_By_User_ID] uniqueidentifier NULL,
        [Email_Template_Version_Updated_At] datetimeoffset NULL,
        [Email_Template_Version_Updated_By_User_ID] uniqueidentifier NULL,
        [Email_Template_Version_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Email_Template_Version] PRIMARY KEY ([Email_Template_Version_ID]),
        CONSTRAINT [AK_Email_Template_Version_Company_ID_Email_Template_Version_ID] UNIQUE ([Company_ID], [Email_Template_Version_ID]),
        CONSTRAINT [FK_Email_Template_Version_Email_Template_Company_ID_Email_Template_ID] FOREIGN KEY ([Company_ID], [Email_Template_ID]) REFERENCES [Communication].[Email_Template] ([Company_ID], [Email_Template_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Campaign] (
        [Email_Campaign_ID] uniqueidentifier NOT NULL,
        [Email_Template_Version_ID] uniqueidentifier NULL,
        [Email_Campaign_Subject] nvarchar(500) NOT NULL,
        [Email_Campaign_Body] nvarchar(max) NOT NULL,
        [Email_Campaign_Scheduled_At] datetimeoffset NULL,
        [Email_Campaign_Approved_Content_Hash] char(64) NULL,
        [Email_Campaign_Status] nvarchar(30) NOT NULL,
        [Email_Campaign_Created_At] datetimeoffset NOT NULL,
        [Email_Campaign_Created_By_User_ID] uniqueidentifier NULL,
        [Email_Campaign_Updated_At] datetimeoffset NULL,
        [Email_Campaign_Updated_By_User_ID] uniqueidentifier NULL,
        [Email_Campaign_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Email_Campaign] PRIMARY KEY ([Email_Campaign_ID]),
        CONSTRAINT [AK_Email_Campaign_Company_ID_Email_Campaign_ID] UNIQUE ([Company_ID], [Email_Campaign_ID]),
        CONSTRAINT [FK_Email_Campaign_Email_Template_Version_Company_ID_Email_Template_Version_ID] FOREIGN KEY ([Company_ID], [Email_Template_Version_ID]) REFERENCES [Communication].[Email_Template_Version] ([Company_ID], [Email_Template_Version_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Recipient] (
        [Email_Recipient_ID] uniqueidentifier NOT NULL,
        [Email_Campaign_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Contact_ID] uniqueidentifier NULL,
        [Email_Recipient_Address] nvarchar(320) NOT NULL,
        [Email_Recipient_Personalization_Snapshot] nvarchar(max) NOT NULL,
        [Email_Recipient_Status] nvarchar(30) NOT NULL,
        [Email_Recipient_Created_At] datetimeoffset NOT NULL,
        [Email_Recipient_Created_By_User_ID] uniqueidentifier NULL,
        [Email_Recipient_Updated_At] datetimeoffset NULL,
        [Email_Recipient_Updated_By_User_ID] uniqueidentifier NULL,
        [Email_Recipient_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Email_Recipient] PRIMARY KEY ([Email_Recipient_ID]),
        CONSTRAINT [AK_Email_Recipient_Company_ID_Email_Recipient_ID] UNIQUE ([Company_ID], [Email_Recipient_ID]),
        CONSTRAINT [FK_Email_Recipient_Email_Campaign_Company_ID_Email_Campaign_ID] FOREIGN KEY ([Company_ID], [Email_Campaign_ID]) REFERENCES [Communication].[Email_Campaign] ([Company_ID], [Email_Campaign_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Message] (
        [Email_Message_ID] uniqueidentifier NOT NULL,
        [Email_Campaign_ID] uniqueidentifier NOT NULL,
        [Email_Recipient_ID] uniqueidentifier NOT NULL,
        [Email_Message_Rendered_Subject] nvarchar(500) NOT NULL,
        [Email_Message_Rendered_Body] nvarchar(max) NOT NULL,
        [Email_Message_Attachment_Snapshot] nvarchar(max) NULL,
        [Email_Message_Provider_Message_ID] nvarchar(300) NULL,
        [Email_Message_Status] nvarchar(40) NOT NULL,
        [Email_Message_Created_At] datetimeoffset NOT NULL,
        [Email_Message_Created_By_User_ID] uniqueidentifier NULL,
        [Email_Message_Updated_At] datetimeoffset NULL,
        [Email_Message_Updated_By_User_ID] uniqueidentifier NULL,
        [Email_Message_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Email_Message] PRIMARY KEY ([Email_Message_ID]),
        CONSTRAINT [AK_Email_Message_Company_ID_Email_Message_ID] UNIQUE ([Company_ID], [Email_Message_ID]),
        CONSTRAINT [FK_Email_Message_Email_Campaign_Company_ID_Email_Campaign_ID] FOREIGN KEY ([Company_ID], [Email_Campaign_ID]) REFERENCES [Communication].[Email_Campaign] ([Company_ID], [Email_Campaign_ID]),
        CONSTRAINT [FK_Email_Message_Email_Recipient_Company_ID_Email_Recipient_ID] FOREIGN KEY ([Company_ID], [Email_Recipient_ID]) REFERENCES [Communication].[Email_Recipient] ([Company_ID], [Email_Recipient_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE TABLE [Communication].[Email_Attempt] (
        [Email_Attempt_ID] uniqueidentifier NOT NULL,
        [Email_Message_ID] uniqueidentifier NOT NULL,
        [Email_Attempt_Attempt_Number] int NOT NULL,
        [Email_Attempt_Occurred_At] datetimeoffset NOT NULL,
        [Email_Attempt_Result] nvarchar(40) NOT NULL,
        [Email_Attempt_Provider_Response_Code] nvarchar(50) NULL,
        [Email_Attempt_Error_Summary] nvarchar(1000) NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Email_Attempt_Created_At] datetimeoffset NOT NULL,
        [Email_Attempt_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Email_Attempt] PRIMARY KEY ([Email_Attempt_ID]),
        CONSTRAINT [FK_Email_Attempt_Email_Message_Company_ID_Email_Message_ID] FOREIGN KEY ([Company_ID], [Email_Message_ID]) REFERENCES [Communication].[Email_Message] ([Company_ID], [Email_Message_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Attempt_Company_ID_Email_Message_ID] ON [Communication].[Email_Attempt] ([Company_ID], [Email_Message_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Campaign_Company_ID_Email_Template_Version_ID] ON [Communication].[Email_Campaign] ([Company_ID], [Email_Template_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Message_Company_ID_Email_Campaign_ID_Email_Message_Status] ON [Communication].[Email_Message] ([Company_ID], [Email_Campaign_ID], [Email_Message_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Message_Company_ID_Email_Recipient_ID] ON [Communication].[Email_Message] ([Company_ID], [Email_Recipient_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Recipient_Company_ID_Email_Campaign_ID_Email_Recipient_Status] ON [Communication].[Email_Recipient] ([Company_ID], [Email_Campaign_ID], [Email_Recipient_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Recipient_Contact_ID] ON [Communication].[Email_Recipient] ([Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Email_Recipient_Employee_ID] ON [Communication].[Email_Recipient] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Email_Template_Company_ID_Email_Template_Code] ON [Communication].[Email_Template] ([Company_ID], [Email_Template_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Email_Template_Version_Company_ID_Email_Template_ID_Email_Template_Version_Version_Number] ON [Communication].[Email_Template_Version] ([Company_ID], [Email_Template_ID], [Email_Template_Version_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Notification_Company_ID_User_ID_Notification_Read_At] ON [Communication].[Notification] ([Company_ID], [User_ID], [Notification_Read_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Notification_Notification_Deduplication_Key] ON [Communication].[Notification] ([Notification_Deduplication_Key]) WHERE [Notification_Deduplication_Key] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Notification_Notification_Source_Type_Notification_Source_ID] ON [Communication].[Notification] ([Notification_Source_Type], [Notification_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Notification_User_ID] ON [Communication].[Notification] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111075921_InitialCreate'
)
BEGIN
    INSERT INTO [Communication].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111075921_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    CREATE TABLE [Communication].[Channel_Message] (
        [Channel_Message_ID] uniqueidentifier NOT NULL,
        [Channel_Message_Channel] nvarchar(30) NOT NULL,
        [Channel_Message_Address] nvarchar(200) NOT NULL,
        [Contact_ID] uniqueidentifier NULL,
        [Channel_Message_Body] nvarchar(2000) NOT NULL,
        [Channel_Message_Source_Type] nvarchar(80) NOT NULL,
        [Channel_Message_Source_ID] uniqueidentifier NULL,
        [Channel_Message_Status] nvarchar(30) NOT NULL,
        [Channel_Message_Attempt_Count] int NOT NULL,
        [Channel_Message_Next_Attempt_At] datetimeoffset NULL,
        [Channel_Message_Provider_Message_ID] nvarchar(200) NULL,
        [Channel_Message_Last_Error] nvarchar(1000) NULL,
        [Channel_Message_Sent_At] datetimeoffset NULL,
        [Channel_Message_Created_At] datetimeoffset NOT NULL,
        [Channel_Message_Created_By_User_ID] uniqueidentifier NULL,
        [Channel_Message_Updated_At] datetimeoffset NULL,
        [Channel_Message_Updated_By_User_ID] uniqueidentifier NULL,
        [Channel_Message_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Channel_Message] PRIMARY KEY ([Channel_Message_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    CREATE INDEX [IX_Channel_Message_Channel_Message_Source_Type_Channel_Message_Source_ID] ON [Communication].[Channel_Message] ([Channel_Message_Source_Type], [Channel_Message_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    CREATE INDEX [IX_Channel_Message_Company_ID_Channel_Message_Status_Channel_Message_Next_Attempt_At] ON [Communication].[Channel_Message] ([Company_ID], [Channel_Message_Status], [Channel_Message_Next_Attempt_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    CREATE INDEX [IX_Channel_Message_Company_ID_Contact_ID] ON [Communication].[Channel_Message] ([Company_ID], [Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    CREATE INDEX [IX_Channel_Message_Contact_ID] ON [Communication].[Channel_Message] ([Contact_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114030714_ChannelMessages'
)
BEGIN
    INSERT INTO [Communication].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114030714_ChannelMessages', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160826_MobileDevices'
)
BEGIN
    CREATE TABLE [Communication].[Mobile_Device] (
        [Mobile_Device_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Mobile_Device_Push_Token] nvarchar(200) NOT NULL,
        [Mobile_Device_Platform] nvarchar(20) NOT NULL,
        [Mobile_Device_Name] nvarchar(200) NULL,
        [Mobile_Device_Last_Seen_At] datetimeoffset NOT NULL,
        [Mobile_Device_Notified_Until] datetimeoffset NULL,
        [Mobile_Device_Last_Error] nvarchar(500) NULL,
        [Mobile_Device_Status] nvarchar(30) NOT NULL,
        [Mobile_Device_Created_At] datetimeoffset NOT NULL,
        [Mobile_Device_Created_By_User_ID] uniqueidentifier NULL,
        [Mobile_Device_Updated_At] datetimeoffset NULL,
        [Mobile_Device_Updated_By_User_ID] uniqueidentifier NULL,
        [Mobile_Device_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Mobile_Device] PRIMARY KEY ([Mobile_Device_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160826_MobileDevices'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Mobile_Device_Company_ID_Mobile_Device_Push_Token] ON [Communication].[Mobile_Device] ([Company_ID], [Mobile_Device_Push_Token]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160826_MobileDevices'
)
BEGIN
    CREATE INDEX [IX_Mobile_Device_Company_ID_Mobile_Device_Status_User_ID] ON [Communication].[Mobile_Device] ([Company_ID], [Mobile_Device_Status], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160826_MobileDevices'
)
BEGIN
    CREATE INDEX [IX_Mobile_Device_User_ID] ON [Communication].[Mobile_Device] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114160826_MobileDevices'
)
BEGIN
    INSERT INTO [Communication].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114160826_MobileDevices', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122235519_ZaloOaConnection'
)
BEGIN
    CREATE TABLE [Communication].[Zalo_OA_Connection] (
        [Zalo_OA_Connection_ID] uniqueidentifier NOT NULL,
        [Zalo_OA_Connection_OA_ID] nvarchar(50) NULL,
        [Zalo_OA_Connection_Access_Token] nvarchar(max) NULL,
        [Zalo_OA_Connection_Access_Token_Expires_At] datetimeoffset NULL,
        [Zalo_OA_Connection_Refresh_Token] nvarchar(max) NULL,
        [Zalo_OA_Connection_Refresh_Token_Expires_At] datetimeoffset NULL,
        [Zalo_OA_Connection_Last_Refreshed_At] datetimeoffset NULL,
        [Zalo_OA_Connection_Last_Error] nvarchar(500) NULL,
        [Zalo_OA_Connection_Status] nvarchar(30) NOT NULL,
        [Zalo_OA_Connection_Created_At] datetimeoffset NOT NULL,
        [Zalo_OA_Connection_Created_By_User_ID] uniqueidentifier NULL,
        [Zalo_OA_Connection_Updated_At] datetimeoffset NULL,
        [Zalo_OA_Connection_Updated_By_User_ID] uniqueidentifier NULL,
        [Zalo_OA_Connection_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Zalo_OA_Connection] PRIMARY KEY ([Zalo_OA_Connection_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122235519_ZaloOaConnection'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Zalo_OA_Connection_Company_ID] ON [Communication].[Zalo_OA_Connection] ([Company_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122235519_ZaloOaConnection'
)
BEGIN
    INSERT INTO [Communication].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261122235519_ZaloOaConnection', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    ALTER TABLE [Communication].[Channel_Message] ADD [Channel_Message_Fallback_Address] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    ALTER TABLE [Communication].[Channel_Message] ADD [Channel_Message_Fallback_Of_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    ALTER TABLE [Communication].[Channel_Message] ADD [Channel_Message_Variables] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    ALTER TABLE [Communication].[Channel_Message] ADD [Zalo_Template_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    CREATE TABLE [Communication].[Zalo_OA_Follower] (
        [Zalo_OA_Follower_ID] uniqueidentifier NOT NULL,
        [Zalo_OA_Follower_User_ID] nvarchar(50) NOT NULL,
        [Zalo_OA_Follower_Status] nvarchar(30) NOT NULL,
        [Zalo_OA_Follower_Source] nvarchar(30) NULL,
        [Zalo_OA_Follower_Followed_At] datetimeoffset NULL,
        [Zalo_OA_Follower_Unfollowed_At] datetimeoffset NULL,
        [Zalo_OA_Follower_Last_Interaction_At] datetimeoffset NULL,
        [Zalo_OA_Follower_Shared_Name] nvarchar(200) NULL,
        [Zalo_OA_Follower_Shared_Phone] nvarchar(20) NULL,
        [Zalo_OA_Follower_Shared_At] datetimeoffset NULL,
        [Zalo_OA_Follower_Created_At] datetimeoffset NOT NULL,
        [Zalo_OA_Follower_Created_By_User_ID] uniqueidentifier NULL,
        [Zalo_OA_Follower_Updated_At] datetimeoffset NULL,
        [Zalo_OA_Follower_Updated_By_User_ID] uniqueidentifier NULL,
        [Zalo_OA_Follower_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Zalo_OA_Follower] PRIMARY KEY ([Zalo_OA_Follower_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    CREATE TABLE [Communication].[Zalo_Template] (
        [Zalo_Template_ID] uniqueidentifier NOT NULL,
        [Zalo_Template_Zalo_ID] nvarchar(50) NOT NULL,
        [Zalo_Template_Name] nvarchar(200) NOT NULL,
        [Zalo_Template_Zalo_Status] nvarchar(30) NULL,
        [Zalo_Template_Tag] nvarchar(30) NULL,
        [Zalo_Template_Price] decimal(18,2) NULL,
        [Zalo_Template_Params] nvarchar(max) NULL,
        [Zalo_Template_Param_Map] nvarchar(max) NULL,
        [Zalo_Template_Preview_Url] nvarchar(500) NULL,
        [Zalo_Template_Is_Fallback] bit NOT NULL,
        [Zalo_Template_Last_Synced_At] datetimeoffset NULL,
        [Zalo_Template_Status] nvarchar(30) NOT NULL,
        [Zalo_Template_Created_At] datetimeoffset NOT NULL,
        [Zalo_Template_Created_By_User_ID] uniqueidentifier NULL,
        [Zalo_Template_Updated_At] datetimeoffset NULL,
        [Zalo_Template_Updated_By_User_ID] uniqueidentifier NULL,
        [Zalo_Template_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Zalo_Template] PRIMARY KEY ([Zalo_Template_ID]),
        CONSTRAINT [AK_Zalo_Template_Company_ID_Zalo_Template_ID] UNIQUE ([Company_ID], [Zalo_Template_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    CREATE INDEX [IX_Channel_Message_Company_ID_Zalo_Template_ID] ON [Communication].[Channel_Message] ([Company_ID], [Zalo_Template_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Zalo_OA_Follower_Company_ID_Zalo_OA_Follower_User_ID] ON [Communication].[Zalo_OA_Follower] ([Company_ID], [Zalo_OA_Follower_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Zalo_Template_Company_ID_Zalo_Template_Zalo_ID] ON [Communication].[Zalo_Template] ([Company_ID], [Zalo_Template_Zalo_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    ALTER TABLE [Communication].[Channel_Message] ADD CONSTRAINT [FK_Channel_Message_Zalo_Template_Company_ID_Zalo_Template_ID] FOREIGN KEY ([Company_ID], [Zalo_Template_ID]) REFERENCES [Communication].[Zalo_Template] ([Company_ID], [Zalo_Template_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Communication].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261123010802_ZaloTemplatesFollowers'
)
BEGIN
    INSERT INTO [Communication].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261123010802_ZaloTemplatesFollowers', N'10.0.15');
END;

COMMIT;
GO

