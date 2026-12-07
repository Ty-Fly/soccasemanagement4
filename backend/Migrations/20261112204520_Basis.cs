using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class Basis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'[dbo].[Cases]')
      AND name = N'Status'
      AND (system_type_id <> 231 OR max_length <> 64))
BEGIN
    ALTER TABLE [dbo].[Cases] ALTER COLUMN [Status] nvarchar(32) NOT NULL;
END;

IF COL_LENGTH(N'dbo.Cases', N'AssignedToUserId') IS NULL
    ALTER TABLE [dbo].[Cases] ADD [AssignedToUserId] int NULL;

IF OBJECT_ID(N'[dbo].[HandoverReports]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[HandoverReports] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [Title] nvarchar(max) NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_HandoverReports] PRIMARY KEY ([Id])
    );
END;

IF OBJECT_ID(N'[dbo].[TimelineEntries]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[TimelineEntries] (
        [Id] int NOT NULL IDENTITY,
        [TenantId] int NOT NULL,
        [CaseId] int NOT NULL,
        [Type] nvarchar(32) NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [AuthorUserId] int NULL,
        [IsInternal] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TimelineEntries] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TimelineEntries_Cases_CaseId] FOREIGN KEY ([CaseId])
            REFERENCES [dbo].[Cases] ([Id]),
        CONSTRAINT [FK_TimelineEntries_Users_AuthorUserId] FOREIGN KEY ([AuthorUserId])
            REFERENCES [dbo].[Users] ([Id])
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[Cases]') AND name = N'IX_Cases_AssignedToUserId')
    CREATE INDEX [IX_Cases_AssignedToUserId] ON [dbo].[Cases] ([AssignedToUserId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[TimelineEntries]') AND name = N'IX_TimelineEntries_AuthorUserId')
    CREATE INDEX [IX_TimelineEntries_AuthorUserId] ON [dbo].[TimelineEntries] ([AuthorUserId]);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'[dbo].[TimelineEntries]') AND name = N'IX_TimelineEntries_CaseId_CreatedAt')
    CREATE INDEX [IX_TimelineEntries_CaseId_CreatedAt] ON [dbo].[TimelineEntries] ([CaseId], [CreatedAt]);

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'[dbo].[Cases]') AND name = N'FK_Cases_Users_AssignedToUserId')
    ALTER TABLE [dbo].[Cases] ADD CONSTRAINT [FK_Cases_Users_AssignedToUserId]
        FOREIGN KEY ([AssignedToUserId]) REFERENCES [dbo].[Users] ([Id]);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Existing databases may already contain data in tables adopted by this migration.
        }
    }
}
