IF OBJECT_ID(N'[Asset].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Asset') IS NULL EXEC(N'CREATE SCHEMA [Asset];');
    CREATE TABLE [Asset].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Asset') IS NULL EXEC(N'CREATE SCHEMA [Asset];');
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Type] (
        [Equipment_Type_ID] uniqueidentifier NOT NULL,
        [Equipment_Type_Code] nvarchar(30) NOT NULL,
        [Equipment_Type_Name] nvarchar(200) NOT NULL,
        [Equipment_Type_Policy_Status] nvarchar(30) NOT NULL,
        [Equipment_Type_Created_At] datetimeoffset NOT NULL,
        [Equipment_Type_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Type_Updated_At] datetimeoffset NULL,
        [Equipment_Type_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Type_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Type] PRIMARY KEY ([Equipment_Type_ID]),
        CONSTRAINT [AK_Equipment_Type_Company_ID_Equipment_Type_ID] UNIQUE ([Company_ID], [Equipment_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment] (
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Equipment_Type_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NULL,
        [Equipment_Code] nvarchar(30) NOT NULL,
        [Equipment_Name] nvarchar(200) NOT NULL,
        [Equipment_Model] nvarchar(100) NULL,
        [Equipment_Serial_Number] nvarchar(150) NULL,
        [Equipment_Technical_Status] nvarchar(30) NOT NULL,
        [Equipment_Lifecycle_Status] nvarchar(30) NOT NULL,
        [Equipment_Created_At] datetimeoffset NOT NULL,
        [Equipment_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Updated_At] datetimeoffset NULL,
        [Equipment_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment] PRIMARY KEY ([Equipment_ID]),
        CONSTRAINT [AK_Equipment_Company_ID_Equipment_ID] UNIQUE ([Company_ID], [Equipment_ID]),
        CONSTRAINT [FK_Equipment_Equipment_Type_Company_ID_Equipment_Type_ID] FOREIGN KEY ([Company_ID], [Equipment_Type_ID]) REFERENCES [Asset].[Equipment_Type] ([Company_ID], [Equipment_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Assignment] (
        [Equipment_Assignment_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Equipment_Assignment_Start_At] datetimeoffset NOT NULL,
        [Equipment_Assignment_End_At] datetimeoffset NULL,
        [Equipment_Assignment_Status] nvarchar(30) NOT NULL,
        [Equipment_Assignment_Created_At] datetimeoffset NOT NULL,
        [Equipment_Assignment_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Assignment_Updated_At] datetimeoffset NULL,
        [Equipment_Assignment_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Assignment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Assignment] PRIMARY KEY ([Equipment_Assignment_ID]),
        CONSTRAINT [FK_Equipment_Assignment_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Booking] (
        [Equipment_Booking_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Requested_By_User_ID] uniqueidentifier NOT NULL,
        [Equipment_Booking_Start_At] datetimeoffset NOT NULL,
        [Equipment_Booking_End_At] datetimeoffset NOT NULL,
        [Equipment_Booking_Status] nvarchar(30) NOT NULL,
        [Equipment_Booking_Created_At] datetimeoffset NOT NULL,
        [Equipment_Booking_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Booking_Updated_At] datetimeoffset NULL,
        [Equipment_Booking_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Booking_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Booking] PRIMARY KEY ([Equipment_Booking_ID]),
        CONSTRAINT [AK_Equipment_Booking_Company_ID_Equipment_Booking_ID] UNIQUE ([Company_ID], [Equipment_Booking_ID]),
        CONSTRAINT [FK_Equipment_Booking_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Certificate] (
        [Equipment_Certificate_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Previous_Certificate_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Kind] nvarchar(30) NOT NULL,
        [Equipment_Certificate_Number] nvarchar(150) NOT NULL,
        [Equipment_Certificate_Issuer] nvarchar(300) NOT NULL,
        [Equipment_Certificate_Performed_Date] date NOT NULL,
        [Equipment_Certificate_Issued_Date] date NOT NULL,
        [Equipment_Certificate_Valid_From] date NOT NULL,
        [Equipment_Certificate_Valid_To] date NULL,
        [Equipment_Certificate_Valid_From_At] datetimeoffset NOT NULL,
        [Equipment_Certificate_Valid_Until_At] datetimeoffset NULL,
        [Equipment_Certificate_Time_Basis] nvarchar(30) NOT NULL,
        [Equipment_Certificate_No_Expiry] bit NOT NULL,
        [Equipment_Certificate_Acceptance_Result] nvarchar(30) NOT NULL,
        [Equipment_Certificate_Verification_Status] nvarchar(30) NOT NULL,
        [Equipment_Certificate_Lifecycle_Status] nvarchar(30) NOT NULL,
        [Reviewer_User_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Created_At] datetimeoffset NOT NULL,
        [Equipment_Certificate_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Updated_At] datetimeoffset NULL,
        [Equipment_Certificate_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Certificate] PRIMARY KEY ([Equipment_Certificate_ID]),
        CONSTRAINT [AK_Equipment_Certificate_Company_ID_Equipment_Certificate_ID] UNIQUE ([Company_ID], [Equipment_Certificate_ID]),
        CONSTRAINT [FK_Equipment_Certificate_Equipment_Certificate_Company_ID_Previous_Certificate_ID] FOREIGN KEY ([Company_ID], [Previous_Certificate_ID]) REFERENCES [Asset].[Equipment_Certificate] ([Company_ID], [Equipment_Certificate_ID]),
        CONSTRAINT [FK_Equipment_Certificate_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Requirement] (
        [Equipment_Requirement_ID] uniqueidentifier NOT NULL,
        [Equipment_Type_ID] uniqueidentifier NULL,
        [Equipment_ID] uniqueidentifier NULL,
        [Equipment_Requirement_Kind] nvarchar(30) NOT NULL,
        [Equipment_Requirement_Scope] nvarchar(500) NOT NULL,
        [Equipment_Requirement_Is_Required] bit NOT NULL,
        [Equipment_Requirement_Expiry_Required] bit NOT NULL,
        [Equipment_Requirement_Version_Number] int NOT NULL,
        [Equipment_Requirement_Effective_From] date NOT NULL,
        [Equipment_Requirement_Effective_To] date NULL,
        [Equipment_Requirement_Basis] nvarchar(1000) NOT NULL,
        [Equipment_Requirement_Created_At] datetimeoffset NOT NULL,
        [Equipment_Requirement_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Requirement_Updated_At] datetimeoffset NULL,
        [Equipment_Requirement_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Requirement_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Requirement] PRIMARY KEY ([Equipment_Requirement_ID]),
        CONSTRAINT [FK_Equipment_Requirement_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID]),
        CONSTRAINT [FK_Equipment_Requirement_Equipment_Type_Company_ID_Equipment_Type_ID] FOREIGN KEY ([Company_ID], [Equipment_Type_ID]) REFERENCES [Asset].[Equipment_Type] ([Company_ID], [Equipment_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Maintenance_Request] (
        [Maintenance_Request_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Maintenance_Request_Type] nvarchar(30) NOT NULL,
        [Maintenance_Request_Due_Date] date NULL,
        [Maintenance_Request_Cost] decimal(19,4) NULL,
        [Maintenance_Request_Result] nvarchar(max) NULL,
        [Maintenance_Request_Status] nvarchar(30) NOT NULL,
        [Maintenance_Request_Created_At] datetimeoffset NOT NULL,
        [Maintenance_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Maintenance_Request_Updated_At] datetimeoffset NULL,
        [Maintenance_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Maintenance_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Maintenance_Request] PRIMARY KEY ([Maintenance_Request_ID]),
        CONSTRAINT [FK_Maintenance_Request_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Eligibility_Log] (
        [Equipment_Eligibility_Log_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Equipment_Booking_ID] uniqueidentifier NULL,
        [Equipment_Eligibility_Log_Evaluated_At] datetimeoffset NOT NULL,
        [Equipment_Eligibility_Log_Use_From] datetimeoffset NOT NULL,
        [Equipment_Eligibility_Log_Use_To] datetimeoffset NOT NULL,
        [Equipment_Eligibility_Log_Result] nvarchar(30) NOT NULL,
        [Equipment_Eligibility_Log_Reasons] nvarchar(max) NOT NULL,
        [Equipment_Eligibility_Log_Evidence_Snapshot] nvarchar(max) NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Equipment_Eligibility_Log_Created_At] datetimeoffset NOT NULL,
        [Equipment_Eligibility_Log_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Equipment_Eligibility_Log] PRIMARY KEY ([Equipment_Eligibility_Log_ID]),
        CONSTRAINT [FK_Equipment_Eligibility_Log_Equipment_Booking_Company_ID_Equipment_Booking_ID] FOREIGN KEY ([Company_ID], [Equipment_Booking_ID]) REFERENCES [Asset].[Equipment_Booking] ([Company_ID], [Equipment_Booking_ID]),
        CONSTRAINT [FK_Equipment_Eligibility_Log_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Certificate_Document] (
        [Equipment_Certificate_Document_ID] uniqueidentifier NOT NULL,
        [Equipment_Certificate_ID] uniqueidentifier NOT NULL,
        [Document_Version_ID] uniqueidentifier NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Equipment_Certificate_Document_Created_At] datetimeoffset NOT NULL,
        [Equipment_Certificate_Document_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Equipment_Certificate_Document] PRIMARY KEY ([Equipment_Certificate_Document_ID]),
        CONSTRAINT [FK_Equipment_Certificate_Document_Equipment_Certificate_Company_ID_Equipment_Certificate_ID] FOREIGN KEY ([Company_ID], [Equipment_Certificate_ID]) REFERENCES [Asset].[Equipment_Certificate] ([Company_ID], [Equipment_Certificate_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Certificate_Scope] (
        [Equipment_Certificate_Scope_ID] uniqueidentifier NOT NULL,
        [Equipment_Certificate_ID] uniqueidentifier NOT NULL,
        [Equipment_Certificate_Scope_Parameter] nvarchar(200) NOT NULL,
        [Equipment_Certificate_Scope_Range] nvarchar(300) NULL,
        [Equipment_Certificate_Scope_Unit] nvarchar(50) NULL,
        [Equipment_Certificate_Scope_Assessment] nvarchar(500) NOT NULL,
        [Equipment_Certificate_Scope_Created_At] datetimeoffset NOT NULL,
        [Equipment_Certificate_Scope_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Scope_Updated_At] datetimeoffset NULL,
        [Equipment_Certificate_Scope_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Certificate_Scope_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Certificate_Scope] PRIMARY KEY ([Equipment_Certificate_Scope_ID]),
        CONSTRAINT [FK_Equipment_Certificate_Scope_Equipment_Certificate_Company_ID_Equipment_Certificate_ID] FOREIGN KEY ([Company_ID], [Equipment_Certificate_ID]) REFERENCES [Asset].[Equipment_Certificate] ([Company_ID], [Equipment_Certificate_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Equipment_Company_ID_Equipment_Code] ON [Asset].[Equipment] ([Company_ID], [Equipment_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Company_ID_Equipment_Type_ID] ON [Asset].[Equipment] ([Company_ID], [Equipment_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Item_ID] ON [Asset].[Equipment] ([Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Assignment_Company_ID_Equipment_ID_Equipment_Assignment_Start_At] ON [Asset].[Equipment_Assignment] ([Company_ID], [Equipment_ID], [Equipment_Assignment_Start_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Assignment_Department_ID] ON [Asset].[Equipment_Assignment] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Assignment_Employee_ID] ON [Asset].[Equipment_Assignment] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Booking_Company_ID_Equipment_ID_Equipment_Booking_Start_At] ON [Asset].[Equipment_Booking] ([Company_ID], [Equipment_ID], [Equipment_Booking_Start_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Booking_Requested_By_User_ID] ON [Asset].[Equipment_Booking] ([Requested_By_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Certificate_Company_ID_Equipment_ID_Equipment_Certificate_Kind_Equipment_Certificate_Valid_From_At] ON [Asset].[Equipment_Certificate] ([Company_ID], [Equipment_ID], [Equipment_Certificate_Kind], [Equipment_Certificate_Valid_From_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Certificate_Company_ID_Previous_Certificate_ID] ON [Asset].[Equipment_Certificate] ([Company_ID], [Previous_Certificate_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Certificate_Reviewer_User_ID] ON [Asset].[Equipment_Certificate] ([Reviewer_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Equipment_Certificate_Document_Company_ID_Equipment_Certificate_ID_Document_Version_ID] ON [Asset].[Equipment_Certificate_Document] ([Company_ID], [Equipment_Certificate_ID], [Document_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Certificate_Document_Document_Version_ID] ON [Asset].[Equipment_Certificate_Document] ([Document_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Certificate_Scope_Company_ID_Equipment_Certificate_ID] ON [Asset].[Equipment_Certificate_Scope] ([Company_ID], [Equipment_Certificate_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Eligibility_Log_Company_ID_Equipment_Booking_ID] ON [Asset].[Equipment_Eligibility_Log] ([Company_ID], [Equipment_Booking_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Eligibility_Log_Company_ID_Equipment_ID] ON [Asset].[Equipment_Eligibility_Log] ([Company_ID], [Equipment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Equipment_Requirement_Company_ID_Equipment_ID] ON [Asset].[Equipment_Requirement] ([Company_ID], [Equipment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Equipment_Requirement_Company_ID_Equipment_Type_ID_Equipment_ID_Equipment_Requirement_Kind_Equipment_Requirement_Version_Num~] ON [Asset].[Equipment_Requirement] ([Company_ID], [Equipment_Type_ID], [Equipment_ID], [Equipment_Requirement_Kind], [Equipment_Requirement_Version_Number]) WHERE [Equipment_Type_ID] IS NOT NULL AND [Equipment_ID] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Equipment_Type_Company_ID_Equipment_Type_Code] ON [Asset].[Equipment_Type] ([Company_ID], [Equipment_Type_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Maintenance_Request_Company_ID_Equipment_ID] ON [Asset].[Maintenance_Request] ([Company_ID], [Equipment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111070554_InitialCreate'
)
BEGIN
    INSERT INTO [Asset].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111070554_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061217_EquipmentOriginRecertification'
)
BEGIN
    CREATE TABLE [Asset].[Equipment_Origin] (
        [Equipment_Origin_ID] uniqueidentifier NOT NULL,
        [Equipment_ID] uniqueidentifier NOT NULL,
        [Equipment_Origin_Source_Type] nvarchar(80) NOT NULL,
        [Equipment_Origin_Source_ID] uniqueidentifier NOT NULL,
        [Equipment_Origin_Sequence] int NOT NULL,
        [Equipment_Origin_Reference_ID] uniqueidentifier NULL,
        [Equipment_Origin_Created_At] datetimeoffset NOT NULL,
        [Equipment_Origin_Created_By_User_ID] uniqueidentifier NULL,
        [Equipment_Origin_Updated_At] datetimeoffset NULL,
        [Equipment_Origin_Updated_By_User_ID] uniqueidentifier NULL,
        [Equipment_Origin_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Equipment_Origin] PRIMARY KEY ([Equipment_Origin_ID]),
        CONSTRAINT [FK_Equipment_Origin_Equipment_Company_ID_Equipment_ID] FOREIGN KEY ([Company_ID], [Equipment_ID]) REFERENCES [Asset].[Equipment] ([Company_ID], [Equipment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061217_EquipmentOriginRecertification'
)
BEGIN
    CREATE INDEX [IX_Equipment_Origin_Company_ID_Equipment_ID] ON [Asset].[Equipment_Origin] ([Company_ID], [Equipment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061217_EquipmentOriginRecertification'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Equipment_Origin_Company_ID_Equipment_Origin_Source_Type_Equipment_Origin_Source_ID_Equipment_Origin_Sequence] ON [Asset].[Equipment_Origin] ([Company_ID], [Equipment_Origin_Source_Type], [Equipment_Origin_Source_ID], [Equipment_Origin_Sequence]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061217_EquipmentOriginRecertification'
)
BEGIN
    CREATE INDEX [IX_Equipment_Origin_Equipment_Origin_Source_Type_Equipment_Origin_Source_ID] ON [Asset].[Equipment_Origin] ([Equipment_Origin_Source_Type], [Equipment_Origin_Source_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Asset].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212061217_EquipmentOriginRecertification'
)
BEGIN
    INSERT INTO [Asset].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212061217_EquipmentOriginRecertification', N'10.0.15');
END;

COMMIT;
GO

