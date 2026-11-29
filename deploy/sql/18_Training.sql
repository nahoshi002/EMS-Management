IF OBJECT_ID(N'[Training].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Training') IS NULL EXEC(N'CREATE SCHEMA [Training];');
    CREATE TABLE [Training].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Training') IS NULL EXEC(N'CREATE SCHEMA [Training];');
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE TABLE [Training].[Training_Course] (
        [Training_Course_ID] uniqueidentifier NOT NULL,
        [Training_Course_Code] nvarchar(30) NOT NULL,
        [Training_Course_Name] nvarchar(200) NOT NULL,
        [Training_Course_Start_At] datetimeoffset NOT NULL,
        [Training_Course_End_At] datetimeoffset NOT NULL,
        [Training_Course_Budget_Amount] decimal(19,4) NULL,
        [Training_Course_Status] nvarchar(30) NOT NULL,
        [Training_Course_Created_At] datetimeoffset NOT NULL,
        [Training_Course_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Course_Updated_At] datetimeoffset NULL,
        [Training_Course_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Course_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Course] PRIMARY KEY ([Training_Course_ID]),
        CONSTRAINT [AK_Training_Course_Company_ID_Training_Course_ID] UNIQUE ([Company_ID], [Training_Course_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE TABLE [Training].[Training_Course_Detail] (
        [Training_Course_Detail_ID] uniqueidentifier NOT NULL,
        [Training_Course_ID] uniqueidentifier NOT NULL,
        [Credential_Type_ID] uniqueidentifier NULL,
        [Training_Course_Detail_Instructor] nvarchar(300) NULL,
        [Training_Course_Detail_Location] nvarchar(300) NULL,
        [Training_Course_Detail_Currency_Code] char(3) NULL,
        [Training_Course_Detail_Actual_Cost] decimal(19,4) NULL,
        [Training_Course_Detail_Created_At] datetimeoffset NOT NULL,
        [Training_Course_Detail_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Course_Detail_Updated_At] datetimeoffset NULL,
        [Training_Course_Detail_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Course_Detail_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Course_Detail] PRIMARY KEY ([Training_Course_Detail_ID]),
        CONSTRAINT [FK_Training_Course_Detail_Training_Course_Company_ID_Training_Course_ID] FOREIGN KEY ([Company_ID], [Training_Course_ID]) REFERENCES [Training].[Training_Course] ([Company_ID], [Training_Course_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE TABLE [Training].[Training_Enrollment] (
        [Training_Enrollment_ID] uniqueidentifier NOT NULL,
        [Training_Course_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Training_Enrollment_Attendance_Result] nvarchar(50) NULL,
        [Training_Enrollment_Completion_Result] nvarchar(50) NULL,
        [Training_Enrollment_Assessment_Result] nvarchar(100) NULL,
        [Employee_Credential_ID] uniqueidentifier NULL,
        [Training_Enrollment_Created_At] datetimeoffset NOT NULL,
        [Training_Enrollment_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Enrollment_Updated_At] datetimeoffset NULL,
        [Training_Enrollment_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Enrollment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Enrollment] PRIMARY KEY ([Training_Enrollment_ID]),
        CONSTRAINT [AK_Training_Enrollment_Company_ID_Training_Enrollment_ID] UNIQUE ([Company_ID], [Training_Enrollment_ID]),
        CONSTRAINT [FK_Training_Enrollment_Training_Course_Company_ID_Training_Course_ID] FOREIGN KEY ([Company_ID], [Training_Course_ID]) REFERENCES [Training].[Training_Course] ([Company_ID], [Training_Course_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE TABLE [Training].[Training_Need] (
        [Training_Need_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Position_ID] uniqueidentifier NULL,
        [Credential_Type_ID] uniqueidentifier NULL,
        [Training_Course_ID] uniqueidentifier NULL,
        [Training_Need_Objective] nvarchar(1000) NOT NULL,
        [Training_Need_Reason] nvarchar(1000) NOT NULL,
        [Training_Need_Status] nvarchar(30) NOT NULL,
        [Training_Need_Created_At] datetimeoffset NOT NULL,
        [Training_Need_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Need_Updated_At] datetimeoffset NULL,
        [Training_Need_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Need_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Need] PRIMARY KEY ([Training_Need_ID]),
        CONSTRAINT [FK_Training_Need_Training_Course_Company_ID_Training_Course_ID] FOREIGN KEY ([Company_ID], [Training_Course_ID]) REFERENCES [Training].[Training_Course] ([Company_ID], [Training_Course_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE TABLE [Training].[Training_Enrollment_State] (
        [Training_Enrollment_State_ID] uniqueidentifier NOT NULL,
        [Training_Enrollment_ID] uniqueidentifier NOT NULL,
        [Training_Enrollment_State_Status] nvarchar(30) NOT NULL,
        [Training_Enrollment_State_Approved_At] datetimeoffset NULL,
        [Training_Enrollment_State_Reason] nvarchar(1000) NULL,
        [Training_Enrollment_State_Created_At] datetimeoffset NOT NULL,
        [Training_Enrollment_State_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Enrollment_State_Updated_At] datetimeoffset NULL,
        [Training_Enrollment_State_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Enrollment_State_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Enrollment_State] PRIMARY KEY ([Training_Enrollment_State_ID]),
        CONSTRAINT [FK_Training_Enrollment_State_Training_Enrollment_Company_ID_Training_Enrollment_ID] FOREIGN KEY ([Company_ID], [Training_Enrollment_ID]) REFERENCES [Training].[Training_Enrollment] ([Company_ID], [Training_Enrollment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Training_Course_Company_ID_Training_Course_Code] ON [Training].[Training_Course] ([Company_ID], [Training_Course_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Training_Course_Detail_Company_ID_Training_Course_ID] ON [Training].[Training_Course_Detail] ([Company_ID], [Training_Course_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Course_Detail_Credential_Type_ID] ON [Training].[Training_Course_Detail] ([Credential_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Enrollment_Company_ID_Training_Course_ID] ON [Training].[Training_Enrollment] ([Company_ID], [Training_Course_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Enrollment_Employee_Credential_ID] ON [Training].[Training_Enrollment] ([Employee_Credential_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Enrollment_Employee_ID] ON [Training].[Training_Enrollment] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Enrollment_Employee_ID_Training_Course_ID] ON [Training].[Training_Enrollment] ([Employee_ID], [Training_Course_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Training_Enrollment_State_Company_ID_Training_Enrollment_ID] ON [Training].[Training_Enrollment_State] ([Company_ID], [Training_Enrollment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Need_Company_ID_Training_Course_ID] ON [Training].[Training_Need] ([Company_ID], [Training_Course_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Need_Credential_Type_ID] ON [Training].[Training_Need] ([Credential_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Need_Employee_ID] ON [Training].[Training_Need] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Training_Need_Position_ID] ON [Training].[Training_Need] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084224_InitialCreate'
)
BEGIN
    INSERT INTO [Training].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112084224_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE TABLE [Training].[Training_Commitment] (
        [Training_Commitment_ID] uniqueidentifier NOT NULL,
        [Training_Enrollment_ID] uniqueidentifier NOT NULL,
        [Training_Commitment_Service_Months] int NOT NULL,
        [Training_Commitment_Amount] decimal(19,4) NOT NULL,
        [Training_Commitment_Currency_Code] char(3) NOT NULL,
        [Training_Commitment_Start_Date] date NOT NULL,
        [Training_Commitment_End_Date] date NOT NULL,
        [Signed_Document_ID] uniqueidentifier NULL,
        [Training_Commitment_Status] nvarchar(30) NOT NULL,
        [Training_Commitment_Created_At] datetimeoffset NOT NULL,
        [Training_Commitment_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Commitment_Updated_At] datetimeoffset NULL,
        [Training_Commitment_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Commitment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Commitment] PRIMARY KEY ([Training_Commitment_ID]),
        CONSTRAINT [AK_Training_Commitment_Company_ID_Training_Commitment_ID] UNIQUE ([Company_ID], [Training_Commitment_ID]),
        CONSTRAINT [FK_Training_Commitment_Training_Enrollment_Company_ID_Training_Enrollment_ID] FOREIGN KEY ([Company_ID], [Training_Enrollment_ID]) REFERENCES [Training].[Training_Enrollment] ([Company_ID], [Training_Enrollment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE TABLE [Training].[Training_Repayment] (
        [Training_Repayment_ID] uniqueidentifier NOT NULL,
        [Training_Commitment_ID] uniqueidentifier NOT NULL,
        [Training_Repayment_Basis_Date] date NOT NULL,
        [Training_Repayment_Calculated_Amount] decimal(19,4) NOT NULL,
        [Training_Repayment_Amount] decimal(19,4) NOT NULL,
        [Training_Repayment_Currency_Code] char(3) NOT NULL,
        [Training_Repayment_Note] nvarchar(1000) NULL,
        [Training_Repayment_Collected_On] date NULL,
        [Evidence_Document_ID] uniqueidentifier NULL,
        [Training_Repayment_Status] nvarchar(30) NOT NULL,
        [Training_Repayment_Created_At] datetimeoffset NOT NULL,
        [Training_Repayment_Created_By_User_ID] uniqueidentifier NULL,
        [Training_Repayment_Updated_At] datetimeoffset NULL,
        [Training_Repayment_Updated_By_User_ID] uniqueidentifier NULL,
        [Training_Repayment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Training_Repayment] PRIMARY KEY ([Training_Repayment_ID]),
        CONSTRAINT [FK_Training_Repayment_Training_Commitment_Company_ID_Training_Commitment_ID] FOREIGN KEY ([Company_ID], [Training_Commitment_ID]) REFERENCES [Training].[Training_Commitment] ([Company_ID], [Training_Commitment_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Training_Commitment_Company_ID_Training_Enrollment_ID] ON [Training].[Training_Commitment] ([Company_ID], [Training_Enrollment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE INDEX [IX_Training_Commitment_Signed_Document_ID] ON [Training].[Training_Commitment] ([Signed_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Training_Repayment_Company_ID_Training_Commitment_ID] ON [Training].[Training_Repayment] ([Company_ID], [Training_Commitment_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    CREATE INDEX [IX_Training_Repayment_Evidence_Document_ID] ON [Training].[Training_Repayment] ([Evidence_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Training].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113165820_TrainingCommitments'
)
BEGIN
    INSERT INTO [Training].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113165820_TrainingCommitments', N'10.0.14');
END;

COMMIT;
GO

