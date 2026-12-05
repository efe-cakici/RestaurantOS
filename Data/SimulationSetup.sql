
-- ============================================================
-- RESTAURANTOS | SIMULATION STATE SETUP
-- Database: RestaurantOS
-- Version: 1.0
--
-- Purpose:
-- Persist the simulation clock between application sessions.
--
-- One simulation day = 1800 seconds (30 minutes).
-- Time does not advance while the application is closed.
--
-- Safe to run again:
-- Existing elapsed time is never reset.
-- ============================================================

USE [RestaurantOS];
GO


-- ============================================================
-- 01. SIMULATION STATE TABLE
-- ============================================================

IF OBJECT_ID(N'dbo.SimulationState', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SimulationState
    (
        -- Only one simulation record is allowed.
        SimulationStateId TINYINT NOT NULL
            CONSTRAINT PK_SimulationState PRIMARY KEY,

        -- Total active application time in seconds.
        TotalElapsedSeconds BIGINT NOT NULL
            CONSTRAINT DF_SimulationState_Elapsed
            DEFAULT (0),

        -- Last successful save timestamp (UTC).
        LastSavedAtUtc DATETIME2(0) NOT NULL
            CONSTRAINT DF_SimulationState_LastSaved
            DEFAULT SYSUTCDATETIME(),

        -- Prevent additional simulation records.
        CONSTRAINT CK_SimulationState_SingleRecord
            CHECK (SimulationStateId = 1),

        -- Prevent negative time values.
        CONSTRAINT CK_SimulationState_Elapsed
            CHECK (TotalElapsedSeconds >= 0)
    );
END;
GO


-- ============================================================
-- 02. INITIAL SIMULATION RECORD
-- ============================================================

-- Insert the initial state only if it does not exist.
-- Never overwrite an existing clock.

IF NOT EXISTS
(
    SELECT 1
    FROM dbo.SimulationState WITH (UPDLOCK, HOLDLOCK)
    WHERE SimulationStateId = 1
)
BEGIN
    INSERT INTO dbo.SimulationState
    (
        SimulationStateId,
        TotalElapsedSeconds
    )
    VALUES
    (
        1,
        0
    );
END;
GO


-- ============================================================
-- 03. VERIFICATION
-- ============================================================

SELECT
    SimulationStateId,
    TotalElapsedSeconds,
    LastSavedAtUtc,

    -- Calculated simulation day
    (TotalElapsedSeconds / 1800) + 1 AS DayNumber,

    -- Elapsed seconds within the current day
    TotalElapsedSeconds % 1800 AS DayElapsedSeconds,

    -- Seconds remaining in the current day
    1800 - (TotalElapsedSeconds % 1800)
        AS DayRemainingSeconds

FROM dbo.SimulationState;
GO

