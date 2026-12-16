/*
  Tickets, paged. @OnlyMine limits to tickets the caller reported or is assigned (people who may only raise tickets).
  @Status 'Open' means anything not Resolved or Closed. @Breached: past the response or resolution target.
*/
CREATE OR ALTER PROCEDURE Ticket.usp_Ticket_Search
    @OnlyMine          BIT = 0,
    @Search            NVARCHAR(100) = NULL,
    @Status            VARCHAR(12) = NULL,
    @Priority          VARCHAR(10) = NULL,
    @CategoryCode      NVARCHAR(50) = NULL,
    @AssignedUserName  NVARCHAR(100) = NULL,
    @AssignedToMe      BIT = 0,
    @Unassigned        BIT = 0,
    @AssetTag          NVARCHAR(60) = NULL,
    @Breached          BIT = 0,
    @Escalated         BIT = 0,
    @PageNumber        INT = 1,
    @PageSize          INT = 25,
    @TenantId          INT,
    @UserId            BIGINT,
    @CorrelationId     VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    IF @TenantId IS NULL OR @TenantId <> CAST(SESSION_CONTEXT(N'TenantId') AS INT)
        THROW 53001, 'TENANT_MISMATCH|The request tenant does not match the connection tenant.', 1;
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 200 SET @PageSize = 25;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Like NVARCHAR(210) = CASE WHEN @Search IS NULL THEN NULL
        ELSE REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%' END;
    DECLARE @AssigneeId BIGINT = CASE WHEN @AssignedUserName IS NULL THEN NULL
        ELSE ISNULL((SELECT UserId FROM Security.UserAccount WHERE TenantId = @TenantId AND NormalizedUserName = UPPER(@AssignedUserName)), -1) END;
    DECLARE @AssetId BIGINT = CASE WHEN @AssetTag IS NULL THEN NULL
        ELSE ISNULL((SELECT AssetId FROM Asset.vw_AssetRef WHERE TenantId = @TenantId AND AssetTag = @AssetTag), -1) END;
    DECLARE @CategoryId INT = CASE WHEN @CategoryCode IS NULL THEN NULL
        ELSE ISNULL((SELECT CategoryId FROM Ticket.Category WHERE TenantId = @TenantId AND Code = @CategoryCode), -1) END;

    SELECT t.TicketId INTO #Hit
    FROM Ticket.Ticket t
    WHERE t.TenantId = @TenantId
      AND (@OnlyMine = 0 OR t.ReportedByUserId = @UserId OR t.AssignedUserId = @UserId)
      AND (@Status IS NULL OR (@Status = 'Open' AND t.Status NOT IN ('Resolved', 'Closed')) OR t.Status = @Status)
      AND (@Priority IS NULL OR t.Priority = @Priority)
      AND (@CategoryId IS NULL OR t.CategoryId = @CategoryId)
      AND (@AssigneeId IS NULL OR t.AssignedUserId = @AssigneeId)
      AND (@AssignedToMe = 0 OR t.AssignedUserId = @UserId)
      AND (@Unassigned = 0 OR t.AssignedUserId IS NULL)
      AND (@AssetId IS NULL OR t.AssetId = @AssetId)
      AND (@Escalated = 0 OR t.EscalationLevel > 0)
      AND (@Breached = 0 OR ISNULL(t.FirstRespondedAt, @Now) > t.ResponseDueAt
           OR (CASE WHEN t.Status = 'OnHold' THEN t.OnHoldSince ELSE ISNULL(t.ResolvedAt, @Now) END) > t.ResolutionDueAt)
      AND (@Like IS NULL OR t.TicketNo LIKE @Like OR t.Title LIKE N'%' + @Like)
    OPTION (RECOMPILE);

    SELECT t.TicketNo, t.Title, c.Name AS CategoryName, t.Priority, t.Severity, t.Status, a.AssetTag, a.Name AS AssetName,
           r.DisplayName AS ReportedByName, u.DisplayName AS AssignedUserDisplayName, t.ResponseDueAt, t.ResolutionDueAt, t.EscalationLevel,
           CAST(CASE WHEN ISNULL(t.FirstRespondedAt, @Now) > t.ResponseDueAt THEN 1 ELSE 0 END AS BIT) AS ResponseBreached,
           CAST(CASE WHEN (CASE WHEN t.Status = 'OnHold' THEN t.OnHoldSince ELSE ISNULL(t.ResolvedAt, @Now) END) > t.ResolutionDueAt THEN 1 ELSE 0 END AS BIT) AS ResolutionBreached,
           t.CreatedAt, t.ModifiedAt
    FROM #Hit h
    INNER JOIN Ticket.Ticket t ON t.TicketId = h.TicketId
    INNER JOIN Ticket.Category c ON c.CategoryId = t.CategoryId
    LEFT JOIN Asset.vw_AssetRef a ON a.AssetId = t.AssetId AND a.TenantId = @TenantId
    LEFT JOIN Security.UserAccount r ON r.UserId = t.ReportedByUserId
    LEFT JOIN Security.UserAccount u ON u.UserId = t.AssignedUserId
    ORDER BY CASE WHEN t.Status IN ('Resolved', 'Closed') THEN 1 ELSE 0 END,
             CASE t.Priority WHEN 'Critical' THEN 1 WHEN 'High' THEN 2 WHEN 'Medium' THEN 3 ELSE 4 END,
             t.ResolutionDueAt, t.TicketId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT_BIG(*) FROM #Hit;
END;
GO
