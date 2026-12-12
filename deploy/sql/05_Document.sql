IF OBJECT_ID(N'[Document].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Document') IS NULL EXEC(N'CREATE SCHEMA [Document];');
    CREATE TABLE [Document].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Document') IS NULL EXEC(N'CREATE SCHEMA [Document];');
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE TABLE [Document].[Document] (
        [Document_ID] uniqueidentifier NOT NULL,
        [Document_Code] nvarchar(80) NOT NULL,
        [Document_Name] nvarchar(300) NOT NULL,
        [Document_Type] nvarchar(50) NOT NULL,
        [Document_Classification] nvarchar(30) NOT NULL,
        [Document_Status] nvarchar(30) NOT NULL,
        [Document_Created_At] datetimeoffset NOT NULL,
        [Document_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Updated_At] datetimeoffset NULL,
        [Document_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document] PRIMARY KEY ([Document_ID]),
        CONSTRAINT [AK_Document_Company_ID_Document_ID] UNIQUE ([Company_ID], [Document_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE TABLE [Document].[Document_Link] (
        [Document_Link_ID] uniqueidentifier NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Document_Link_Source_Type] nvarchar(100) NOT NULL,
        [Document_Link_Source_ID] uniqueidentifier NOT NULL,
        [Document_Link_Access_Policy] nvarchar(100) NOT NULL,
        [Document_Link_Created_At] datetimeoffset NOT NULL,
        [Document_Link_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Link_Updated_At] datetimeoffset NULL,
        [Document_Link_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Link_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Link] PRIMARY KEY ([Document_Link_ID]),
        CONSTRAINT [FK_Document_Link_Document_Company_ID_Document_ID] FOREIGN KEY ([Company_ID], [Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE TABLE [Document].[Document_Version] (
        [Document_Version_ID] uniqueidentifier NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Document_Version_Version_Number] int NOT NULL,
        [Document_Version_Storage_Key] nvarchar(500) NOT NULL,
        [Document_Version_File_Name] nvarchar(300) NOT NULL,
        [Document_Version_Mime_Type] nvarchar(150) NOT NULL,
        [Document_Version_Size_Bytes] bigint NOT NULL,
        [Document_Version_Checksum] char(64) NOT NULL,
        [Document_Version_Effective_From] date NULL,
        [Document_Version_Effective_To] date NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Document_Version_Created_At] datetimeoffset NOT NULL,
        [Document_Version_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Document_Version] PRIMARY KEY ([Document_Version_ID]),
        CONSTRAINT [AK_Document_Version_Company_ID_Document_Version_ID] UNIQUE ([Company_ID], [Document_Version_ID]),
        CONSTRAINT [FK_Document_Version_Document_Company_ID_Document_ID] FOREIGN KEY ([Company_ID], [Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE TABLE [Document].[Document_Read] (
        [Document_Read_ID] uniqueidentifier NOT NULL,
        [Document_Version_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Document_Read_Read_At] datetimeoffset NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Document_Read_Created_At] datetimeoffset NOT NULL,
        [Document_Read_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Document_Read] PRIMARY KEY ([Document_Read_ID]),
        CONSTRAINT [FK_Document_Read_Document_Version_Company_ID_Document_Version_ID] FOREIGN KEY ([Company_ID], [Document_Version_ID]) REFERENCES [Document].[Document_Version] ([Company_ID], [Document_Version_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Company_ID_Document_Code] ON [Document].[Document] ([Company_ID], [Document_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Document_Link_Company_ID_Document_ID] ON [Document].[Document_Link] ([Company_ID], [Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Document_Link_Document_Link_Source_Type_Document_Link_Source_ID] ON [Document].[Document_Link] ([Document_Link_Source_Type], [Document_Link_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Read_Company_ID_Document_Version_ID_User_ID] ON [Document].[Document_Read] ([Company_ID], [Document_Version_ID], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Document_Read_User_ID] ON [Document].[Document_Read] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Version_Company_ID_Document_ID_Document_Version_Version_Number] ON [Document].[Document_Version] ([Company_ID], [Document_ID], [Document_Version_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111000751_InitialCreate'
)
BEGIN
    INSERT INTO [Document].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111000751_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE TABLE [Document].[Document_Assignment] (
        [Document_Assignment_ID] uniqueidentifier NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Department_ID] uniqueidentifier NULL,
        [Document_Assignment_Instruction] nvarchar(2000) NOT NULL,
        [Document_Assignment_Due_Date] date NULL,
        [Document_Assignment_Status] nvarchar(30) NOT NULL,
        [Document_Assignment_Result] nvarchar(2000) NULL,
        [Document_Assignment_Completed_At] datetimeoffset NULL,
        [Document_Assignment_Completed_By_User_ID] uniqueidentifier NULL,
        [Document_Assignment_Created_At] datetimeoffset NOT NULL,
        [Document_Assignment_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Assignment_Updated_At] datetimeoffset NULL,
        [Document_Assignment_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Assignment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Assignment] PRIMARY KEY ([Document_Assignment_ID]),
        CONSTRAINT [FK_Document_Assignment_Document_Company_ID_Document_ID] FOREIGN KEY ([Company_ID], [Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE TABLE [Document].[Document_Read_Requirement] (
        [Document_Read_Requirement_ID] uniqueidentifier NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Document_Version_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Department_ID] uniqueidentifier NULL,
        [Document_Read_Requirement_Due_Date] date NULL,
        [Document_Read_Requirement_Status] nvarchar(30) NOT NULL,
        [Document_Read_Requirement_Created_At] datetimeoffset NOT NULL,
        [Document_Read_Requirement_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Read_Requirement_Updated_At] datetimeoffset NULL,
        [Document_Read_Requirement_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Read_Requirement_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Read_Requirement] PRIMARY KEY ([Document_Read_Requirement_ID]),
        CONSTRAINT [FK_Document_Read_Requirement_Document_Company_ID_Document_ID] FOREIGN KEY ([Company_ID], [Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID]),
        CONSTRAINT [FK_Document_Read_Requirement_Document_Version_Company_ID_Document_Version_ID] FOREIGN KEY ([Company_ID], [Document_Version_ID]) REFERENCES [Document].[Document_Version] ([Company_ID], [Document_Version_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE TABLE [Document].[Document_Type] (
        [Document_Type_ID] uniqueidentifier NOT NULL,
        [Document_Type_Code] nvarchar(30) NOT NULL,
        [Document_Type_Name] nvarchar(200) NOT NULL,
        [Document_Type_Symbol] nvarchar(20) NOT NULL,
        [Document_Type_Retention_Years] int NULL,
        [Document_Type_Status] nvarchar(30) NOT NULL,
        [Document_Type_Created_At] datetimeoffset NOT NULL,
        [Document_Type_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Type_Updated_At] datetimeoffset NULL,
        [Document_Type_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Type_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Type] PRIMARY KEY ([Document_Type_ID]),
        CONSTRAINT [AK_Document_Type_Company_ID_Document_Type_ID] UNIQUE ([Company_ID], [Document_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE TABLE [Document].[Document_Detail] (
        [Document_Detail_ID] uniqueidentifier NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Document_Type_ID] uniqueidentifier NOT NULL,
        [Document_Detail_Direction] nvarchar(30) NOT NULL,
        [Document_Detail_Number] nvarchar(50) NULL,
        [Document_Detail_Book_Year] int NULL,
        [Document_Detail_Document_Date] date NULL,
        [Document_Detail_Received_Date] date NULL,
        [Document_Detail_Urgency] nvarchar(30) NOT NULL,
        [Document_Detail_Counterparty] nvarchar(255) NULL,
        [Document_Detail_Summary] nvarchar(2000) NULL,
        [Document_Detail_Retention_Until] date NULL,
        [Document_Detail_Created_At] datetimeoffset NOT NULL,
        [Document_Detail_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Detail_Updated_At] datetimeoffset NULL,
        [Document_Detail_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Detail_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Detail] PRIMARY KEY ([Document_Detail_ID]),
        CONSTRAINT [FK_Document_Detail_Document_Company_ID_Document_ID] FOREIGN KEY ([Company_ID], [Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID]),
        CONSTRAINT [FK_Document_Detail_Document_Type_Company_ID_Document_Type_ID] FOREIGN KEY ([Company_ID], [Document_Type_ID]) REFERENCES [Document].[Document_Type] ([Company_ID], [Document_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Assignment_Company_ID_Department_ID_Document_Assignment_Status] ON [Document].[Document_Assignment] ([Company_ID], [Department_ID], [Document_Assignment_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Assignment_Company_ID_Document_ID] ON [Document].[Document_Assignment] ([Company_ID], [Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Assignment_Company_ID_Employee_ID_Document_Assignment_Status] ON [Document].[Document_Assignment] ([Company_ID], [Employee_ID], [Document_Assignment_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Assignment_Department_ID] ON [Document].[Document_Assignment] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Assignment_Employee_ID] ON [Document].[Document_Assignment] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Detail_Company_ID_Department_ID] ON [Document].[Document_Detail] ([Company_ID], [Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Detail_Company_ID_Document_Detail_Retention_Until] ON [Document].[Document_Detail] ([Company_ID], [Document_Detail_Retention_Until]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Detail_Company_ID_Document_ID] ON [Document].[Document_Detail] ([Company_ID], [Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Number] ON [Document].[Document_Detail] ([Company_ID], [Document_Type_ID], [Document_Detail_Direction], [Document_Detail_Book_Year], [Document_Detail_Number]) WHERE [Document_Detail_Number] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Detail_Department_ID] ON [Document].[Document_Detail] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Company_ID_Department_ID] ON [Document].[Document_Read_Requirement] ([Company_ID], [Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Company_ID_Document_ID] ON [Document].[Document_Read_Requirement] ([Company_ID], [Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Company_ID_Document_Version_ID_Document_Read_Requirement_Status] ON [Document].[Document_Read_Requirement] ([Company_ID], [Document_Version_ID], [Document_Read_Requirement_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Company_ID_Employee_ID] ON [Document].[Document_Read_Requirement] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Department_ID] ON [Document].[Document_Read_Requirement] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE INDEX [IX_Document_Read_Requirement_Employee_ID] ON [Document].[Document_Read_Requirement] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Type_Company_ID_Document_Type_Code] ON [Document].[Document_Type] ([Company_ID], [Document_Type_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114100653_DocumentRegistry'
)
BEGIN
    INSERT INTO [Document].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114100653_DocumentRegistry', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    ALTER TABLE [Document].[Document_Type] ADD [Document_Type_Approval_Mode] nvarchar(30) NOT NULL DEFAULT N'Inherit';
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    ALTER TABLE [Document].[Document_Type] ADD [Document_Type_Number_Mode] nvarchar(30) NOT NULL DEFAULT N'Manual';
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    ALTER TABLE [Document].[Document_Type] ADD [Document_Type_Number_Pattern] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    ALTER TABLE [Document].[Document_Detail] ADD [Document_Detail_Attachment_Context] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    ALTER TABLE [Document].[Document_Detail] ADD [Document_Detail_Sequence] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    CREATE TABLE [Document].[Document_Attachment_Profile] (
        [Document_Attachment_Profile_ID] uniqueidentifier NOT NULL,
        [Document_Attachment_Profile_Context] nvarchar(50) NOT NULL,
        [Document_Type_ID] uniqueidentifier NOT NULL,
        [Document_Attachment_Profile_Direction] nvarchar(30) NOT NULL,
        [Document_Attachment_Profile_Name_Template] nvarchar(200) NOT NULL,
        [Document_Attachment_Profile_Status] nvarchar(30) NOT NULL,
        [Document_Attachment_Profile_Created_At] datetimeoffset NOT NULL,
        [Document_Attachment_Profile_Created_By_User_ID] uniqueidentifier NULL,
        [Document_Attachment_Profile_Updated_At] datetimeoffset NULL,
        [Document_Attachment_Profile_Updated_By_User_ID] uniqueidentifier NULL,
        [Document_Attachment_Profile_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Document_Attachment_Profile] PRIMARY KEY ([Document_Attachment_Profile_ID]),
        CONSTRAINT [FK_Document_Attachment_Profile_Document_Type_Company_ID_Document_Type_ID] FOREIGN KEY ([Company_ID], [Document_Type_ID]) REFERENCES [Document].[Document_Type] ([Company_ID], [Document_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence] ON [Document].[Document_Detail] ([Company_ID], [Document_Type_ID], [Document_Detail_Direction], [Document_Detail_Book_Year], [Document_Detail_Sequence]) WHERE [Document_Detail_Sequence] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Document_Attachment_Profile_Company_ID_Document_Attachment_Profile_Context] ON [Document].[Document_Attachment_Profile] ([Company_ID], [Document_Attachment_Profile_Context]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    CREATE INDEX [IX_Document_Attachment_Profile_Company_ID_Document_Type_ID] ON [Document].[Document_Attachment_Profile] ([Company_ID], [Document_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210021453_DocumentNumberingAttachments'
)
BEGIN
    INSERT INTO [Document].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210021453_DocumentNumberingAttachments', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    DROP INDEX [IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence] ON [Document].[Document_Detail];
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    ALTER TABLE [Document].[Document_Type] ADD [Document_Type_Issuer_Mode] nvarchar(30) NOT NULL DEFAULT N'Company';
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    ALTER TABLE [Document].[Document_Type] ADD [Issuer_Department_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    ALTER TABLE [Document].[Document_Detail] ADD [Issuer_Department_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    CREATE INDEX [IX_Document_Type_Issuer_Department_ID] ON [Document].[Document_Type] ([Issuer_Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    UPDATE [Document].[Document_Detail] SET [Document_Detail_Sequence] = NULL WHERE [Document_Detail_Sequence] IS NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Document_Detail_Company_ID_Issuer_Department_ID_Document_Detail_Book_Year_Document_Detail_Sequence] ON [Document].[Document_Detail] ([Company_ID], [Issuer_Department_ID], [Document_Detail_Book_Year], [Document_Detail_Sequence]) WHERE [Document_Detail_Sequence] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    CREATE INDEX [IX_Document_Detail_Issuer_Department_ID] ON [Document].[Document_Detail] ([Issuer_Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210030824_DocumentNumberingIssuer'
)
BEGIN
    INSERT INTO [Document].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210030824_DocumentNumberingIssuer', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055736_DocumentReplacement'
)
BEGIN
    ALTER TABLE [Document].[Document_Detail] ADD [Replaces_Document_ID] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055736_DocumentReplacement'
)
BEGIN
    CREATE INDEX [IX_Document_Detail_Company_ID_Replaces_Document_ID] ON [Document].[Document_Detail] ([Company_ID], [Replaces_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055736_DocumentReplacement'
)
BEGIN
    ALTER TABLE [Document].[Document_Detail] ADD CONSTRAINT [FK_Document_Detail_Document_Company_ID_Replaces_Document_ID] FOREIGN KEY ([Company_ID], [Replaces_Document_ID]) REFERENCES [Document].[Document] ([Company_ID], [Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Document].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055736_DocumentReplacement'
)
BEGIN
    INSERT INTO [Document].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212055736_DocumentReplacement', N'10.0.15');
END;

COMMIT;
GO

