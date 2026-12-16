USE MandiDirectDB;
GO

IF OBJECT_ID('dbo.PasswordResetCodes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PasswordResetCodes (
        ResetID INT IDENTITY(1,1) NOT NULL,
        UserID INT NOT NULL,
        CodeHash NVARCHAR(64) NOT NULL,
        CodeSalt NVARCHAR(64) NOT NULL,
        ExpiresAt DATETIME NOT NULL,
        FailedAttempts INT NOT NULL
            CONSTRAINT DF_PasswordResetCodes_FailedAttempts DEFAULT 0,
        IsUsed BIT NOT NULL
            CONSTRAINT DF_PasswordResetCodes_IsUsed DEFAULT 0,
        CreatedAt DATETIME NOT NULL
            CONSTRAINT DF_PasswordResetCodes_CreatedAt DEFAULT GETDATE(),
        CONSTRAINT PK_PasswordResetCodes PRIMARY KEY (ResetID),
        CONSTRAINT FK_PasswordResetCodes_Users FOREIGN KEY (UserID)
            REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_PasswordResetCodes_FailedAttempts
            CHECK (FailedAttempts BETWEEN 0 AND 5),
        CONSTRAINT CK_PasswordResetCodes_CodeHash
            CHECK (LEN(CodeHash) = 64),
        CONSTRAINT CK_PasswordResetCodes_CodeSalt
            CHECK (LEN(CodeSalt) = 64),
        CONSTRAINT CK_PasswordResetCodes_Expiry
            CHECK (ExpiresAt >= CreatedAt)
    );

    CREATE INDEX IX_PasswordResetCodes_User_Request
        ON dbo.PasswordResetCodes (UserID, CreatedAt);
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_CreatePasswordResetCode
    @Email NVARCHAR(100),
    @CodeHash NVARCHAR(64),
    @CodeSalt NVARCHAR(64),
    @Result INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @Email = LOWER(LTRIM(RTRIM(@Email)));
    SET @Result = 0;

    DECLARE @UserID INT;
    SELECT @UserID = UserID
    FROM dbo.Users
    WHERE LOWER(LTRIM(RTRIM(Email))) = @Email;

    IF @UserID IS NULL
        RETURN;

    IF (
        SELECT COUNT(*)
        FROM dbo.PasswordResetCodes
        WHERE UserID = @UserID
          AND CreatedAt >= DATEADD(MINUTE, -60, GETDATE())
    ) >= 3
    BEGIN
        SET @Result = 2;
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.PasswordResetCodes
        SET IsUsed = 1
        WHERE UserID = @UserID AND IsUsed = 0;

        INSERT INTO dbo.PasswordResetCodes
            (UserID, CodeHash, CodeSalt, ExpiresAt)
        VALUES
            (@UserID, @CodeHash, @CodeSalt, DATEADD(MINUTE, 10, GETDATE()));

        SET @Result = 1;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.sp_VerifyPasswordReset
    @Email NVARCHAR(100),
    @Code NVARCHAR(6),
    @NewPasswordHash NVARCHAR(256),
    @Result INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET @Email = LOWER(LTRIM(RTRIM(@Email)));
    SET @Result = 0;

    DECLARE @UserID INT;
    SELECT @UserID = UserID
    FROM dbo.Users
    WHERE LOWER(LTRIM(RTRIM(Email))) = @Email;

    IF @UserID IS NULL
    BEGIN
        SET @Result = 3;
        RETURN;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @ResetID INT;
        DECLARE @CodeSalt NVARCHAR(64);
        DECLARE @StoredHash NVARCHAR(64);
        DECLARE @FailedAttempts INT;

        SELECT TOP (1)
            @ResetID = ResetID,
            @CodeSalt = CodeSalt,
            @StoredHash = CodeHash,
            @FailedAttempts = FailedAttempts
        FROM dbo.PasswordResetCodes
        WHERE UserID = @UserID
          AND IsUsed = 0
          AND ExpiresAt > GETDATE()
        ORDER BY ResetID DESC;

        IF @ResetID IS NULL
        BEGIN
            SET @Result = 3;
            COMMIT TRANSACTION;
            RETURN;
        END;

        IF @FailedAttempts >= 5
        BEGIN
            UPDATE dbo.PasswordResetCodes
            SET IsUsed = 1
            WHERE ResetID = @ResetID;

            SET @Result = 4;
            COMMIT TRANSACTION;
            RETURN;
        END;

        DECLARE @CandidateHash NVARCHAR(64);
        SET @CandidateHash =
            LOWER(CONVERT(NVARCHAR(64),
                HASHBYTES('SHA2_256', CONCAT(@CodeSalt, '|', @Code)), 2));

        IF @CandidateHash <> @StoredHash
        BEGIN
            UPDATE dbo.PasswordResetCodes
            SET FailedAttempts = FailedAttempts + 1,
                IsUsed = CASE WHEN FailedAttempts + 1 >= 5 THEN 1 ELSE 0 END
            WHERE ResetID = @ResetID;

            SET @Result = 2;
            COMMIT TRANSACTION;
            RETURN;
        END;

        UPDATE dbo.Users
        SET Password = @NewPasswordHash
        WHERE UserID = @UserID;

        UPDATE dbo.PasswordResetCodes
        SET IsUsed = 1
        WHERE ResetID = @ResetID;

        SET @Result = 1;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO
