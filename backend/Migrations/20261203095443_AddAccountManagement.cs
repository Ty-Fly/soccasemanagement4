using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'[dbo].[Users]')
      AND name = N'Email'
      AND system_type_id = 231
      AND max_length = -1)
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = N'IX_Users_Email')
        DROP INDEX [IX_Users_Email] ON [dbo].[Users];
    ALTER TABLE [dbo].[Users] ALTER COLUMN [Email] nvarchar(254) NOT NULL;
END;

IF COL_LENGTH(N'dbo.Users', N'InvitationExpiresAt') IS NULL
    ALTER TABLE [dbo].[Users] ADD [InvitationExpiresAt] datetimeoffset NULL;

IF COL_LENGTH(N'dbo.Users', N'InvitationTokenHash') IS NULL
    ALTER TABLE [dbo].[Users] ADD [InvitationTokenHash] nvarchar(max) NULL;

IF COL_LENGTH(N'dbo.Users', N'IsActive') IS NULL
    ALTER TABLE [dbo].[Users] ADD [IsActive] bit NOT NULL CONSTRAINT [DF_Users_IsActive] DEFAULT (1);

IF COL_LENGTH(N'dbo.Users', N'LastTwoFactorCounter') IS NULL
    ALTER TABLE [dbo].[Users] ADD [LastTwoFactorCounter] bigint NOT NULL CONSTRAINT [DF_Users_LastTwoFactorCounter] DEFAULT (-1);

IF COL_LENGTH(N'dbo.Users', N'TwoFactorEnabled') IS NULL
    ALTER TABLE [dbo].[Users] ADD [TwoFactorEnabled] bit NOT NULL CONSTRAINT [DF_Users_TwoFactorEnabled] DEFAULT (0);

IF COL_LENGTH(N'dbo.Users', N'TwoFactorSecretProtected') IS NULL
    ALTER TABLE [dbo].[Users] ADD [TwoFactorSecretProtected] nvarchar(max) NULL;

IF COL_LENGTH(N'dbo.Cases', N'HandoverItemId') IS NULL
    ALTER TABLE [dbo].[Cases] ADD [HandoverItemId] int NULL;

IF OBJECT_ID(N'[dbo].[HandoverItems]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[HandoverItems] (
        [Id] int NOT NULL IDENTITY,
        [HandoverReportId] int NOT NULL,
        [Category] int NOT NULL,
        [Text] nvarchar(max) NOT NULL,
        [Author] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ClientId] int NULL,
        CONSTRAINT [PK_HandoverItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HandoverItems_HandoverReports_HandoverReportId]
            FOREIGN KEY ([HandoverReportId]) REFERENCES [dbo].[HandoverReports] ([Id]) ON DELETE CASCADE
    );
END;

IF OBJECT_ID(N'[dbo].[IngestApiKeys]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[IngestApiKeys] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [KeyHash] nvarchar(64) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_IngestApiKeys] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_IngestApiKeys_Tenants_TenantId]
            FOREIGN KEY ([TenantId]) REFERENCES [dbo].[Tenants] ([Id])
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = N'IX_Users_Email')
    CREATE UNIQUE INDEX [IX_Users_Email] ON [dbo].[Users] ([Email]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[Cases]') AND name = N'IX_Cases_HandoverItemId')
    CREATE INDEX [IX_Cases_HandoverItemId] ON [dbo].[Cases] ([HandoverItemId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[HandoverItems]') AND name = N'IX_HandoverItems_HandoverReportId')
    CREATE INDEX [IX_HandoverItems_HandoverReportId] ON [dbo].[HandoverItems] ([HandoverReportId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[IngestApiKeys]') AND name = N'IX_IngestApiKeys_KeyHash')
    CREATE UNIQUE INDEX [IX_IngestApiKeys_KeyHash] ON [dbo].[IngestApiKeys] ([KeyHash]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[IngestApiKeys]') AND name = N'IX_IngestApiKeys_TenantId')
    CREATE INDEX [IX_IngestApiKeys_TenantId] ON [dbo].[IngestApiKeys] ([TenantId]);

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'[dbo].[Cases]') AND name = N'FK_Cases_HandoverItems_HandoverItemId')
    ALTER TABLE [dbo].[Cases] ADD CONSTRAINT [FK_Cases_HandoverItems_HandoverItemId]
        FOREIGN KEY ([HandoverItemId]) REFERENCES [dbo].[HandoverItems] ([Id]);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // This migration may have adopted existing columns and tables, so rollback must not drop data.
        }
    }
}
