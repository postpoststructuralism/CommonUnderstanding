using Microsoft.EntityFrameworkCore;
using CommonUnderstanding.Models;
using CommonUnderstanding.Models.Social;
using CommonUnderstanding.Models.Graph;
using CommonUnderstanding.Models.Widget;

namespace CommonUnderstanding.Data;

/// <summary>
/// Extension methods for conditional PostgreSQL/SQL Server column configuration.
/// </summary>
internal static class DbContextExtensions
{
    /// <summary>
    /// Sets a PostgreSQL-specific column type, but only when the provider is PostgreSQL.
    /// For SQL Server, the property is stored as a JSON string via a value converter.
    /// </summary>
    public static void SetPostgresArrayType<TProperty>(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TProperty> propertyBuilder,
        string postgresType,
        bool isPostgres)
    {
        if (isPostgres)
        {
            propertyBuilder.HasColumnType(postgresType);
        }
    }

    /// <summary>
    /// Applies a filtered index with PostgreSQL-compatible filter syntax only when using PostgreSQL.
    /// </summary>
    public static Microsoft.EntityFrameworkCore.Metadata.Builders.IndexBuilder HasPostgresFilter(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.IndexBuilder indexBuilder,
        string postgresFilter,
        bool isPostgres)
    {
        if (isPostgres)
        {
            indexBuilder.HasFilter(postgresFilter);
        }
        return indexBuilder;
    }

    /// <summary>
    /// Applies a check constraint with PostgreSQL-compatible syntax only when using PostgreSQL.
    /// </summary>
    public static Microsoft.EntityFrameworkCore.Metadata.Builders.TableBuilder HasPostgresCheckConstraint(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.TableBuilder tableBuilder,
        string name,
        string postgresSql,
        bool isPostgres)
    {
        if (isPostgres)
        {
            tableBuilder.HasCheckConstraint(name, postgresSql);
        }
        return tableBuilder;
    }
}

public class ApplicationDbContext : DbContext
{
    /// <summary>
    /// Indicates whether the database provider is PostgreSQL.
    /// Set by the context factory or DI configuration.
    /// </summary>
    public bool IsPostgres { get; init; } = true;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, DatabaseProviderInfo providerInfo)
        : base(options)
    {
        IsPostgres = providerInfo.IsPostgres;
    }

    public DbSet<Argument> Arguments => Set<Argument>();
    public DbSet<ReviewProject> ReviewProjects => Set<ReviewProject>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ProjectSourceVersion> ProjectSourceVersions => Set<ProjectSourceVersion>();
    public DbSet<ProjectClaim> ProjectClaims => Set<ProjectClaim>();
    public DbSet<ProjectClaimRevision> ProjectClaimRevisions => Set<ProjectClaimRevision>();
    public DbSet<ProjectClaimReview> ProjectClaimReviews => Set<ProjectClaimReview>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<Proposition> Propositions => Set<Proposition>();
    public DbSet<Syllogism> Syllogisms => Set<Syllogism>();
    public DbSet<Assumption> Assumptions => Set<Assumption>();
    public DbSet<Qualifier> Qualifiers => Set<Qualifier>();
    public DbSet<Rebuttal> Rebuttals => Set<Rebuttal>();
    public DbSet<EvidenceItem> EvidenceItems => Set<EvidenceItem>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<EvidenceCorpusEntry> EvidenceCorpusEntries => Set<EvidenceCorpusEntry>();
    public DbSet<EvidenceMatchSuggestion> EvidenceMatchSuggestions => Set<EvidenceMatchSuggestion>();
    public DbSet<AdjudicationSummary> AdjudicationSummaries => Set<AdjudicationSummary>();
    public DbSet<Prediction> Predictions => Set<Prediction>();

    // Phase 3 — Common Understanding Graph (legacy)
    public DbSet<CommonUnderstandingNode> CommonUnderstandingNodes => Set<CommonUnderstandingNode>();
    public DbSet<CommonUnderstandingEdge> CommonUnderstandingEdges => Set<CommonUnderstandingEdge>();

    // Phase 3 — Understanding Graph (enhanced successor)
    public DbSet<UnderstandingNode> UnderstandingNodes => Set<UnderstandingNode>();
    public DbSet<UnderstandingEdge> UnderstandingEdges => Set<UnderstandingEdge>();
    public DbSet<ConceptualSchema> ConceptualSchemas => Set<ConceptualSchema>();
    public DbSet<SchemaMembership> SchemaMemberships => Set<SchemaMembership>();
    public DbSet<DialecticalSynthesis> DialecticalSyntheses => Set<DialecticalSynthesis>();
    public DbSet<GraphSnapshot> GraphSnapshots => Set<GraphSnapshot>();

    // Phase 4 — Stakeholders
    public DbSet<Stakeholder> Stakeholders => Set<Stakeholder>();
    public DbSet<StakeholderPosition> StakeholderPositions => Set<StakeholderPosition>();

    // Phase 5 — Comparative Analysis
    public DbSet<ArgumentComparison> ArgumentComparisons => Set<ArgumentComparison>();

    // Emergent Conclusions — historical snapshots
    public DbSet<PersistedEmergentReport> PersistedEmergentReports => Set<PersistedEmergentReport>();

    // Phase 6 — Multi-User Convergence
    public DbSet<UserConnection> UserConnections => Set<UserConnection>();
    public DbSet<SharedItem> SharedItems => Set<SharedItem>();
    public DbSet<ConvergenceMap> ConvergenceMaps => Set<ConvergenceMap>();
    public DbSet<CollaborativeSession> CollaborativeSessions => Set<CollaborativeSession>();

    // Persisted user profiles (durable identity across sessions)
    public DbSet<PersistedUserProfile> UserProfiles => Set<PersistedUserProfile>();

    // Account system (manually-managed, ADFS-ready)
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<Models.CommunityAction.ActionRequest> CommunityActionRequests => Set<Models.CommunityAction.ActionRequest>();
    public DbSet<Models.CommunityAction.TransitionIntake> CommunityActionIntakes => Set<Models.CommunityAction.TransitionIntake>();
    public DbSet<Models.CommunityAction.PlanningNode> CommunityActionPlanningNodes => Set<Models.CommunityAction.PlanningNode>();
    public DbSet<Models.CommunityAction.EconomicNodeListing> CommunityActionNodeListings => Set<Models.CommunityAction.EconomicNodeListing>();
    public DbSet<Models.CommunityAction.EconomicNodeConnection> CommunityActionNodeConnections => Set<Models.CommunityAction.EconomicNodeConnection>();
    public DbSet<Models.CommunityAction.NodeExchange> CommunityActionNodeExchanges => Set<Models.CommunityAction.NodeExchange>();
    public DbSet<Models.CommunityAction.NodeVolunteerCapacity> CommunityActionVolunteerCapacity => Set<Models.CommunityAction.NodeVolunteerCapacity>();
    public DbSet<Models.CommunityAction.NodeWorkItem> CommunityActionNodeWork => Set<Models.CommunityAction.NodeWorkItem>();
    public DbSet<AiUsageCounter> AiUsageCounters => Set<AiUsageCounter>();

    // Pluggable reference frameworks
    public DbSet<ReferenceFramework> ReferenceFrameworks => Set<ReferenceFramework>();
    public DbSet<ReferenceFrameworkOwner> ReferenceFrameworkOwners => Set<ReferenceFrameworkOwner>();
    public DbSet<ReferenceProposition> ReferencePropositions => Set<ReferenceProposition>();
    public DbSet<ReferenceFrameworkRelationship> ReferenceFrameworkRelationships => Set<ReferenceFrameworkRelationship>();

    // ── Phase 2: Social Platform ─────────────────────────────────────────────
    public DbSet<SocialProposition> SocialPropositions => Set<SocialProposition>();
    public DbSet<SocialArgumentProposition> SocialArgumentPropositions => Set<SocialArgumentProposition>();
    public DbSet<SocialArgument> SocialArguments => Set<SocialArgument>();
    public DbSet<ArgumentLink> ArgumentLinks => Set<ArgumentLink>();
    public DbSet<ArgumentVote> ArgumentVotes => Set<ArgumentVote>();
    public DbSet<ArgumentChain> ArgumentChains => Set<ArgumentChain>();
    public DbSet<Worldview> Worldviews => Set<Worldview>();
    public DbSet<WorldviewChain> WorldviewChains => Set<WorldviewChain>();
    public DbSet<WorldviewVote> WorldviewVotes => Set<WorldviewVote>();
    public DbSet<DebateRoom> DebateRooms => Set<DebateRoom>();
    public DbSet<DebateContribution> DebateContributions => Set<DebateContribution>();
    public DbSet<EpistemicProfile> EpistemicProfiles => Set<EpistemicProfile>();
    public DbSet<UserReputation> UserReputations => Set<UserReputation>();
    public DbSet<XPTransaction> XPTransactions => Set<XPTransaction>();
    public DbSet<Moderator> Moderators => Set<Moderator>();
    public DbSet<ModerationFlag> ModerationFlags => Set<ModerationFlag>();
    public DbSet<ModerationAppeal> ModerationAppeals => Set<ModerationAppeal>();
    public DbSet<UserIntegrityAssessment> UserIntegrityAssessments => Set<UserIntegrityAssessment>();
    public DbSet<ClassificationDispute> ClassificationDisputes => Set<ClassificationDispute>();
    public DbSet<DisputeEvidence> DisputeEvidence => Set<DisputeEvidence>();
    public DbSet<ClassificationAuditEntry> ClassificationAuditEntries => Set<ClassificationAuditEntry>();
    public DbSet<UserFeedPreferences> UserFeedPreferences => Set<UserFeedPreferences>();
    public DbSet<FeedImpressionEvent> FeedImpressionEvents => Set<FeedImpressionEvent>();
    public DbSet<ArgumentRecommendationFeature> ArgumentRecommendationFeatures => Set<ArgumentRecommendationFeature>();
    public DbSet<ArgumentRecommendationTag> ArgumentRecommendationTags => Set<ArgumentRecommendationTag>();
    public DbSet<UserRecommendationProfile> UserRecommendationProfiles => Set<UserRecommendationProfile>();
    public DbSet<UserRecommendationTopicAffinity> UserRecommendationTopicAffinities => Set<UserRecommendationTopicAffinity>();
    public DbSet<CommunityRecommendationFeature> CommunityRecommendationFeatures => Set<CommunityRecommendationFeature>();
    public DbSet<RecommendationArgumentWork> RecommendationArgumentWork => Set<RecommendationArgumentWork>();
    public DbSet<RecommendationUserWork> RecommendationUserWork => Set<RecommendationUserWork>();

    // ── Badge System Entities ────────────────────────────────────────────────
    public DbSet<ResolutionEndorsement> ResolutionEndorsements => Set<ResolutionEndorsement>();
    public DbSet<BadgeAwardLog> BadgeAwardLogs => Set<BadgeAwardLog>();
    public DbSet<StructuralResolution> StructuralResolutions => Set<StructuralResolution>();

    // ── Widget / Embeddable Comments ─────────────────────────────────────────
    public DbSet<CommentSite> CommentSites => Set<CommentSite>();
    public DbSet<CommentThread> CommentThreads => Set<CommentThread>();
    public DbSet<ThreadArgument> ThreadArguments => Set<ThreadArgument>();
    public DbSet<ThreadContradiction> ThreadContradictions => Set<ThreadContradiction>();
    public DbSet<WidgetUsage> WidgetUsages => Set<WidgetUsage>();
    public DbSet<CommentModerationItem> CommentModerationItems => Set<CommentModerationItem>();

        // ── Conversation & Journal ───────────────────────────────────────────────
        public DbSet<ConversationRecord> ConversationRecords => Set<ConversationRecord>();
        public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateReviewHistory();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateReviewHistory();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateReviewHistory()
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries().Any(entry => entry.State == EntityState.Modified
            && entry.Entity is ProjectClaimRevision or ProjectSourceVersion or ProjectClaimReview))
            throw new InvalidOperationException("Source versions, claim revisions, and reviews are immutable; append a new record.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Models.CommunityAction.ActionResponse>(entity =>
        {
            entity.ToTable("CommunityActionResponses");
            entity.HasKey(response => new { response.RequestId, response.AccountId });
        });
        modelBuilder.Entity<Models.CommunityAction.ActionRequest>()
            .HasMany(request => request.Responses).WithOne().HasForeignKey(response => response.RequestId);
        modelBuilder.Entity<Models.CommunityAction.PlanningNode>().HasIndex(node => node.StewardId);
        modelBuilder.Entity<Models.CommunityAction.PlanningNode>().HasIndex(node => node.ReaderId);
        modelBuilder.Entity<Models.CommunityAction.EconomicNodeListing>()
            .HasOne<Models.CommunityAction.PlanningNode>().WithOne().HasForeignKey<Models.CommunityAction.EconomicNodeListing>(listing => listing.NodeId);
        modelBuilder.Entity<Models.CommunityAction.EconomicNodeConnection>().HasIndex(connection => connection.ToId);
        modelBuilder.Entity<Models.CommunityAction.NodeExchange>().HasIndex(plan => plan.RequesterId);
        modelBuilder.Entity<Models.CommunityAction.NodeExchange>().HasIndex(plan => plan.ProviderId);
        modelBuilder.Entity<Models.CommunityAction.EconomicNodeConnection>()
            .HasOne<Models.CommunityAction.EconomicNodeListing>().WithMany().HasForeignKey(connection => connection.FromId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Models.CommunityAction.EconomicNodeConnection>()
            .HasOne<Models.CommunityAction.EconomicNodeListing>().WithMany().HasForeignKey(connection => connection.ToId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Models.CommunityAction.NodeWorkItem>()
            .HasOne<Models.CommunityAction.PlanningNode>().WithMany().HasForeignKey(item => item.NodeId);

        modelBuilder.Entity<ReviewProject>(entity =>
        {
            entity.Property(project => project.Name).HasMaxLength(300).IsRequired();
            entity.Property(project => project.OwnerId).HasMaxLength(100).IsRequired();
            entity.Property(project => project.PolicyVersion).HasMaxLength(100).IsRequired();
            entity.HasMany(project => project.Members).WithOne(member => member.Project)
                .HasForeignKey(member => member.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ProjectMember>(entity =>
        {
            entity.HasKey(member => new { member.ProjectId, member.UserId });
            entity.Property(member => member.UserId).HasMaxLength(100);
            entity.Property(member => member.Role).HasConversion<string>().HasMaxLength(30);
        });
        modelBuilder.Entity<ProjectSourceVersion>(entity =>
        {
            entity.HasIndex(source => new { source.ProjectId, source.SourceKey, source.Version }).IsUnique();
            entity.Property(source => source.SourceKey).HasMaxLength(300);
            entity.HasOne<ReviewProject>().WithMany().HasForeignKey(source => source.ProjectId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<ProjectClaim>(entity =>
        {
            entity.Property(claim => claim.ChangeToken).IsConcurrencyToken();
            entity.HasOne<ReviewProject>().WithMany().HasForeignKey(claim => claim.ProjectId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(claim => claim.Revisions).WithOne().HasForeignKey(revision => revision.ClaimId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ProjectClaimRevision>(entity =>
        {
            entity.HasIndex(revision => new { revision.ClaimId, revision.Number }).IsUnique();
            entity.Property(revision => revision.Kind).HasConversion<string>().HasMaxLength(30);
            entity.Property(revision => revision.Origin).HasConversion<string>().HasMaxLength(30);
            entity.Property(revision => revision.Coverage).HasConversion<string>().HasMaxLength(30);
            entity.Property(revision => revision.Lifecycle).HasConversion<string>().HasMaxLength(30);
            entity.HasOne<ProjectSourceVersion>().WithMany().HasForeignKey(revision => revision.SourceVersionId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ProjectClaimRevision>().WithMany().HasForeignKey(revision => revision.PreviousRevisionId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(revision => revision.Reviews).WithOne().HasForeignKey(review => review.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ProjectClaimReview>().Property(review => review.Disposition).HasConversion<string>().HasMaxLength(30);

        // Argument
        modelBuilder.Entity<Argument>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasMany(x => x.Claims)
             .WithOne(c => c.Argument)
             .HasForeignKey(c => c.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AdjudicationSummary)
             .WithOne(a => a.Argument)
             .HasForeignKey<AdjudicationSummary>(a => a.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // Claim
        modelBuilder.Entity<Claim>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasMany(x => x.Premises)
             .WithOne(p => p.Claim)
             .HasForeignKey(p => p.ClaimId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Syllogisms)
             .WithOne(s => s.Claim)
             .HasForeignKey(s => s.ClaimId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Assumptions)
             .WithOne(a => a.Claim)
             .HasForeignKey(a => a.ClaimId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Qualifiers)
             .WithOne(q => q.Claim)
             .HasForeignKey(q => q.ClaimId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Rebuttals)
             .WithOne(r => r.Claim)
             .HasForeignKey(r => r.ClaimId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // Proposition
        modelBuilder.Entity<Proposition>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.EpistemicStatus)
             .HasConversion<string>()
             .HasDefaultValue(EpistemicStatus.Unspecified);
            e.HasMany(x => x.EvidenceItems)
             .WithOne(ev => ev.Proposition)
             .HasForeignKey(ev => ev.PropositionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Prediction>(e =>
        {
            var probabilityConstraint = IsPostgres
                ? "\"Probability\" >= 0 AND \"Probability\" <= 1"
                : "[Probability] >= 0 AND [Probability] <= 1";
            e.ToTable("Predictions", table =>
                table.HasCheckConstraint("CK_Predictions_Probability", probabilityConstraint));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.ResolvedAt });
            e.HasIndex(x => new { x.WorldviewId, x.ResolvedAt });
            e.HasIndex(x => new { x.PropositionId, x.ResolutionDate });
            e.HasOne(x => x.Proposition)
             .WithMany(x => x.Predictions)
             .HasForeignKey(x => x.PropositionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Worldview)
             .WithMany()
             .HasForeignKey(x => x.WorldviewId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // Syllogism
        modelBuilder.Entity<Syllogism>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.InferenceType).HasConversion<string>();
        });

        // EvidenceItem
        modelBuilder.Entity<EvidenceItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Tier).HasConversion<string>();
            e.Property(x => x.Direction).HasConversion<string>();
            e.HasOne(x => x.Source)
             .WithMany(x => x.EvidenceItems)
             .HasForeignKey(x => x.SourceId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.EvidenceCorpusEntry)
             .WithMany()
             .HasForeignKey(x => x.EvidenceCorpusEntryId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Source>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.VerificationStatus).HasConversion<string>();
            e.HasIndex(x => x.Domain).IsUnique();
            e.HasIndex(x => x.PublisherIdentifier).IsUnique();
        });

        modelBuilder.Entity<EvidenceCorpusEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.SuggestedTier).HasConversion<string>();
            e.Property(x => x.VerificationStatus).HasConversion<string>();
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.HasIndex(x => new { x.Provider, x.ExternalId }).IsUnique();
            e.HasIndex(x => x.DOI);
            e.HasOne(x => x.Source)
             .WithMany(x => x.CorpusEntries)
             .HasForeignKey(x => x.SourceId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EvidenceMatchSuggestion>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Direction).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.SuggestedTier).HasConversion<string>();
            e.HasIndex(x => new { x.PropositionId, x.EvidenceCorpusEntryId }).IsUnique();
            e.HasOne(x => x.Proposition)
             .WithMany(x => x.EvidenceMatchSuggestions)
             .HasForeignKey(x => x.PropositionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.EvidenceCorpusEntry)
             .WithMany(x => x.MatchSuggestions)
             .HasForeignKey(x => x.EvidenceCorpusEntryId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.EvidenceItem)
             .WithMany()
             .HasForeignKey(x => x.EvidenceItemId)
               .OnDelete(DeleteBehavior.NoAction);
        });

        // AdjudicationSummary
        modelBuilder.Entity<AdjudicationSummary>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Recommendation).HasConversion<string>();
        });

        // CommonUnderstandingNode
        modelBuilder.Entity<CommonUnderstandingNode>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => x.NormalizedKey);
        });

        // CommonUnderstandingEdge
        modelBuilder.Entity<CommonUnderstandingEdge>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.SourceNode)
             .WithMany(n => n.OutboundEdges)
             .HasForeignKey(x => x.SourceNodeId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TargetNode)
             .WithMany(n => n.InboundEdges)
             .HasForeignKey(x => x.TargetNodeId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // Stakeholder
        modelBuilder.Entity<Stakeholder>(e =>
        {
            e.HasKey(x => x.Id);
        });

        // StakeholderPosition
        modelBuilder.Entity<StakeholderPosition>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Position).HasConversion<string>();
            e.HasOne(x => x.StakeholderRef)
             .WithMany(s => s.Positions)
             .HasForeignKey(x => x.StakeholderId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Argument)
             .WithMany()
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ArgumentComparison
        modelBuilder.Entity<ArgumentComparison>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NetDirection).HasConversion<string>();
            e.HasOne(x => x.ArgumentA)
             .WithMany()
             .HasForeignKey(x => x.ArgumentAId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ArgumentB)
             .WithMany()
             .HasForeignKey(x => x.ArgumentBId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // UserConnection
        modelBuilder.Entity<UserConnection>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => new { x.InitiatorUserId, x.RecipientUserId });
        });

        // SharedItem
        modelBuilder.Entity<SharedItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ItemType).HasConversion<string>();
            e.Property(x => x.Visibility).HasConversion<string>();
            e.HasIndex(x => x.SharedByUserId);
        });

        // ConvergenceMap
        modelBuilder.Entity<ConvergenceMap>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.User1Id, x.User2Id });
        });

        // CollaborativeSession
        modelBuilder.Entity<CollaborativeSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
        });

        // PersistedUserProfile
        modelBuilder.Entity<PersistedUserProfile>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Stage).HasMaxLength(50);
        });

        // UserAccount
        modelBuilder.Entity<UserAccount>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Username).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.IsServiceAccount).HasDefaultValue(false);
        });

        // AiUsageCounter
        modelBuilder.Entity<AiUsageCounter>(e =>
        {
            e.HasKey(x => x.CounterKey);
            e.Property(x => x.CounterKey).HasMaxLength(200).IsRequired();
            e.Property(x => x.RequestCount).IsRequired();
            e.HasIndex(x => x.LastRequestAt);
        });

        modelBuilder.Entity<ReferenceFramework>(e =>
        {
            e.ToTable("ReferenceFrameworks");
            e.HasKey(x => x.Id);
            e.Property(x => x.SourceType).HasConversion<string>();
            e.HasIndex(x => new { x.Name, x.Version });
            e.HasIndex(x => x.IsShared);
        });

        modelBuilder.Entity<ReferenceFrameworkOwner>(e =>
        {
            e.ToTable("ReferenceFrameworkOwners");
            e.HasKey(x => new { x.ReferenceFrameworkId, x.UserId });
            e.HasOne(x => x.ReferenceFramework)
                .WithMany(x => x.Owners)
                .HasForeignKey(x => x.ReferenceFrameworkId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReferenceProposition>(e =>
        {
            e.ToTable("ReferencePropositions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.HasIndex(x => new { x.ReferenceFrameworkId, x.SortOrder });
            e.HasOne(x => x.ReferenceFramework)
                .WithMany(x => x.Propositions)
                .HasForeignKey(x => x.ReferenceFrameworkId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReferenceFrameworkRelationship>(e =>
        {
            var targetConstraint = IsPostgres
                ? "(\"PropositionId\" IS NOT NULL AND \"SocialArgumentId\" IS NULL) OR (\"PropositionId\" IS NULL AND \"SocialArgumentId\" IS NOT NULL)"
                : "([PropositionId] IS NOT NULL AND [SocialArgumentId] IS NULL) OR ([PropositionId] IS NULL AND [SocialArgumentId] IS NOT NULL)";
            e.ToTable("ReferenceFrameworkRelationships", table =>
                table.HasCheckConstraint("CK_ReferenceFrameworkRelationships_ExactlyOneTarget", targetConstraint));
            e.HasKey(x => x.Id);
            e.Property(x => x.RelationshipType).HasConversion<string>();
            e.HasIndex(x => new { x.ReferencePropositionId, x.PropositionId }).IsUnique();
            e.HasIndex(x => new { x.ReferencePropositionId, x.SocialArgumentId }).IsUnique();
            e.HasOne(x => x.ReferenceProposition)
                .WithMany(x => x.Relationships)
                .HasForeignKey(x => x.ReferencePropositionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Proposition)
                .WithMany()
                .HasForeignKey(x => x.PropositionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SocialArgument)
                .WithMany()
                .HasForeignKey(x => x.SocialArgumentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Phase 2: Social Platform Entities ───────────────────────────────

        // SocialProposition
        modelBuilder.Entity<SocialProposition>(e =>
        {
            e.ToTable("SocialPropositions");
            e.HasKey(x => x.Id);
            // pgvector: column type set here; requires Npgsql.EntityFrameworkCore.PostgreSQL with vector support
            // When pgvector NuGet is added, change to HasColumnType("vector(1536)")
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
        });

        // SocialArgument
        modelBuilder.Entity<SocialArgument>(e =>
        {
            e.ToTable("SocialArguments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.Property(x => x.Tags).SetPostgresArrayType("text[]", IsPostgres);
            e.Property(x => x.SchwartzValues).SetPostgresArrayType("text[]", IsPostgres);
            e.HasOne(x => x.ClaimProposition)
             .WithMany()
             .HasForeignKey(x => x.ClaimPropositionId)
             .OnDelete(DeleteBehavior.Restrict)
             .IsRequired(false);
            e.HasIndex(x => x.HotScore)
             .HasPostgresFilter("\"IsPublic\" = true AND \"IsShadowBanned\" = false", IsPostgres)
             .HasDatabaseName("idx_socialarguments_hotscore");
            e.HasIndex(x => x.WilsonScore)
             .HasPostgresFilter("\"IsPublic\" = true AND \"IsShadowBanned\" = false", IsPostgres)
             .HasDatabaseName("idx_socialarguments_wilsonscore");
            e.HasIndex(x => x.CreatedAt)
             .HasPostgresFilter("\"IsPublic\" = true AND \"IsShadowBanned\" = false", IsPostgres)
             .HasDatabaseName("idx_socialarguments_createdat");
            // One social post per source Phase 1 argument (partial unique: ignores native posts).
            e.HasIndex(x => x.SourceArgumentId)
             .IsUnique()
             .HasPostgresFilter("\"SourceArgumentId\" IS NOT NULL", IsPostgres)
             .HasDatabaseName("idx_socialarguments_sourceargumentid");
              e.HasIndex(x => x.GenerationSourceKey)
               .IsUnique()
               .HasPostgresFilter("\"GenerationSourceKey\" IS NOT NULL", IsPostgres)
               .HasDatabaseName("idx_socialarguments_generation_source");
        });

        // SocialArgumentProposition (join table)
        modelBuilder.Entity<SocialArgumentProposition>(e =>
        {
            e.ToTable("SocialArgumentPropositions");
            e.HasKey(x => new { x.ArgumentId, x.PropositionId });
            e.HasOne(x => x.Argument)
             .WithMany(a => a.ArgumentPropositions)
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Proposition)
             .WithMany(p => p.ArgumentPropositions)
             .HasForeignKey(x => x.PropositionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // ArgumentLink
        modelBuilder.Entity<ArgumentLink>(e =>
        {
            e.ToTable("ArgumentLinks");
            e.HasKey(x => x.Id);
            e.Property(x => x.LinkType).HasConversion<string>();
            e.HasOne(x => x.SourceArgument)
             .WithMany(a => a.OutboundLinks)
             .HasForeignKey(x => x.SourceArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TargetArgument)
             .WithMany(a => a.InboundLinks)
             .HasForeignKey(x => x.TargetArgumentId)
             .OnDelete(DeleteBehavior.Restrict);
            // Check constraint: no self-loops
            e.ToTable(t => t.HasPostgresCheckConstraint(
                "CK_ArgumentLinks_NoSelfLoop",
                "\"SourceArgumentId\" <> \"TargetArgumentId\"",
                IsPostgres));
        });

        // ArgumentVote
        modelBuilder.Entity<ArgumentVote>(e =>
        {
            e.ToTable("ArgumentVotes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Vote).HasConversion<string>();
            e.Property(x => x.Rationale).HasConversion<string>();
            e.Property(x => x.IntegrityMultiplier).HasDefaultValue(1.0);
            e.HasIndex(x => new { x.ArgumentId, x.UserId }).IsUnique();
            e.HasOne(x => x.Argument)
             .WithMany(a => a.Votes)
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ArgumentChain
        modelBuilder.Entity<ArgumentChain>(e =>
        {
            e.ToTable("ArgumentChains");
            e.HasKey(x => x.Id);
            e.Property(x => x.Tags).SetPostgresArrayType("text[]", IsPostgres);
            e.Property(x => x.ArgumentIds).SetPostgresArrayType("uuid[]", IsPostgres);
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.HasOne(x => x.RootArgument)
             .WithMany()
             .HasForeignKey(x => x.RootArgumentId)
             .OnDelete(DeleteBehavior.Restrict)
             .IsRequired(false);
        });

        // Worldview
        modelBuilder.Entity<Worldview>(e =>
        {
            e.ToTable("Worldviews");
            e.HasKey(x => x.Id);
            e.Property(x => x.Tags).SetPostgresArrayType("text[]", IsPostgres);
            e.Property(x => x.SchwartzValues).SetPostgresArrayType("text[]", IsPostgres);
            e.Property(x => x.SchwartzVector).SetPostgresArrayType("float8[]", IsPostgres);
            e.Property(x => x.Embedding).SetPostgresArrayType("float4[]", IsPostgres);
        });

        // WorldviewChain (join table)
        modelBuilder.Entity<WorldviewChain>(e =>
        {
            e.ToTable("WorldviewChains");
            e.HasKey(x => new { x.WorldviewId, x.ArgumentChainId });
            e.HasOne(x => x.Worldview)
             .WithMany(w => w.WorldviewChains)
             .HasForeignKey(x => x.WorldviewId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ArgumentChain)
             .WithMany(c => c.WorldviewChains)
             .HasForeignKey(x => x.ArgumentChainId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // WorldviewVote
        modelBuilder.Entity<WorldviewVote>(e =>
        {
            e.ToTable("WorldviewVotes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Vote).HasConversion<string>();
            e.HasIndex(x => new { x.WorldviewId, x.UserId }).IsUnique();
            e.HasOne(x => x.Worldview)
             .WithMany(w => w.Votes)
             .HasForeignKey(x => x.WorldviewId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // DebateRoom
        modelBuilder.Entity<DebateRoom>(e =>
        {
            e.ToTable("DebateRooms");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Format).HasConversion<string>();
            e.Property(x => x.JudgeUserIds).SetPostgresArrayType("text[]", IsPostgres);
            e.HasOne(x => x.MotionProposition)
             .WithMany()
             .HasForeignKey(x => x.MotionPropositionId)
             .OnDelete(DeleteBehavior.SetNull)
             .IsRequired(false);
        });

        // DebateContribution
        modelBuilder.Entity<DebateContribution>(e =>
        {
            e.ToTable("DebateContributions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Role).HasConversion<string>();
            e.HasOne(x => x.DebateRoom)
             .WithMany(d => d.Contributions)
             .HasForeignKey(x => x.DebateRoomId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Argument)
             .WithMany()
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // EpistemicProfile
        modelBuilder.Entity<EpistemicProfile>(e =>
        {
            e.ToTable("EpistemicProfiles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.TopicDomain }).IsUnique();
        });

        modelBuilder.Entity<UserFeedPreferences>(e =>
        {
            e.ToTable("UserFeedPreferences");
            e.HasKey(x => x.UserId);
        });

        modelBuilder.Entity<FeedImpressionEvent>(e =>
        {
            e.ToTable("FeedImpressionEvents");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.ServedAt });
            e.HasIndex(x => new { x.ArgumentId, x.ServedAt });
            e.HasOne(x => x.Argument)
             .WithMany()
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArgumentRecommendationFeature>(e =>
        {
            e.ToTable("ArgumentRecommendationFeatures");
            e.HasKey(x => x.ArgumentId);
            e.HasIndex(x => new { x.IsEligible, x.CreatedAt });
            e.HasIndex(x => new { x.IsEligible, x.CollectiveScore });
            e.HasIndex(x => new { x.IsEligible, x.HotScore });
            e.HasIndex(x => new { x.IsEligible, x.IsAIGenerated, x.CreatedAt });
            e.HasOne<SocialArgument>()
             .WithOne()
             .HasForeignKey<ArgumentRecommendationFeature>(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ArgumentRecommendationTag>(e =>
        {
            e.ToTable("ArgumentRecommendationTags");
            e.HasKey(x => new { x.ArgumentId, x.Tag });
            e.HasIndex(x => new { x.Tag, x.ArgumentId });
            e.HasOne<SocialArgument>()
             .WithMany()
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserRecommendationProfile>(e =>
        {
            e.ToTable("UserRecommendationProfiles");
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.ComputedAt);
        });

        modelBuilder.Entity<UserRecommendationTopicAffinity>(e =>
        {
            e.ToTable("UserRecommendationTopicAffinities");
            e.HasKey(x => new { x.UserId, x.Topic });
            e.HasIndex(x => new { x.Topic, x.Affinity });
        });

        modelBuilder.Entity<CommunityRecommendationFeature>(e =>
        {
            e.ToTable("CommunityRecommendationFeatures");
            e.HasKey(x => new { x.ScopeType, x.ScopeKey });
            e.HasIndex(x => x.ComputedAt);
        });

        modelBuilder.Entity<RecommendationArgumentWork>(e =>
        {
            e.ToTable("RecommendationArgumentWork");
            e.HasKey(x => x.ArgumentId);
            e.HasIndex(x => x.RequestedAt);
            e.HasOne<SocialArgument>()
             .WithOne()
             .HasForeignKey<RecommendationArgumentWork>(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RecommendationUserWork>(e =>
        {
            e.ToTable("RecommendationUserWork");
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.RequestedAt);
        });

        // UserReputation
        modelBuilder.Entity<UserReputation>(e =>
        {
            e.ToTable("UserReputations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Badges).SetPostgresArrayType("text[]", IsPostgres);
            e.HasIndex(x => x.UserId).IsUnique();
        });

        // XPTransaction
        modelBuilder.Entity<XPTransaction>(e =>
        {
            e.ToTable("XPTransactions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId);
        });

        // Moderator
        modelBuilder.Entity<Moderator>(e =>
        {
            e.ToTable("Moderators");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.TopicDomain });
        });

        // ModerationFlag
        modelBuilder.Entity<ModerationFlag>(e =>
        {
            e.ToTable("ModerationFlags");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => x.Status);
        });

        // ModerationAppeal
        modelBuilder.Entity<ModerationAppeal>(e =>
        {
            e.ToTable("ModerationAppeals");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AppellantUserId);
        });

        modelBuilder.Entity<UserIntegrityAssessment>(e =>
        {
            e.ToTable("UserIntegrityAssessments");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.RiskScore);
        });

        modelBuilder.Entity<ClassificationDispute>(e =>
        {
            e.ToTable("ClassificationDisputes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Resolution).HasConversion<string>();
            e.HasIndex(x => new { x.TargetType, x.TargetId });
            e.HasIndex(x => x.Status);
            e.HasMany(x => x.Evidence)
                .WithOne(x => x.Dispute)
                .HasForeignKey(x => x.DisputeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DisputeEvidence>(e =>
        {
            e.ToTable("DisputeEvidence");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.DisputeId);
        });

        modelBuilder.Entity<ClassificationAuditEntry>(e =>
        {
            e.ToTable("ClassificationAuditEntries");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TargetType, x.TargetId, x.CreatedAt });
        });

        // ── Badge System Entities ─────────────────────────────────────────────

        // ResolutionEndorsement
        modelBuilder.Entity<ResolutionEndorsement>(e =>
        {
            e.ToTable("ResolutionEndorsements");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ResolutionId, x.UserId }).IsUnique();
        });

        // BadgeAwardLog
        modelBuilder.Entity<BadgeAwardLog>(e =>
        {
            e.ToTable("BadgeAwardLogs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.BadgeId);
        });

        // StructuralResolution
        modelBuilder.Entity<StructuralResolution>(e =>
        {
            e.ToTable("StructuralResolutions");
            e.HasKey(x => x.Id);
            e.Property(x => x.ResolutionText).IsRequired();
            e.HasIndex(x => x.AuthorId);
            e.HasMany(x => x.Endorsements)
             .WithOne()
             .HasForeignKey(x => x.ResolutionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ── Phase 3: Understanding Graph Entities ─────────────────────────

        // UnderstandingNode
        modelBuilder.Entity<UnderstandingNode>(e =>
        {
            e.ToTable("UnderstandingNodes");
            e.HasKey(x => x.Id);
            e.Property(x => x.SemanticEmbedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.Property(x => x.GraphEmbedding).SetPostgresArrayType("float4[]", IsPostgres);
            e.Property(x => x.SchwartzVector).SetPostgresArrayType("float8[]", IsPostgres);
            e.Property(x => x.MoralFoundationsVector).SetPostgresArrayType("float8[]", IsPostgres);
            e.HasIndex(x => x.NormalizedKey);
            e.HasIndex(x => x.Confidence);
            e.HasIndex(x => x.ControversyScore);
            e.HasMany(x => x.OutboundEdges)
             .WithOne(edge => edge.SourceNode)
             .HasForeignKey(edge => edge.SourceNodeId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.InboundEdges)
             .WithOne(edge => edge.TargetNode)
             .HasForeignKey(edge => edge.TargetNodeId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // UnderstandingEdge
        modelBuilder.Entity<UnderstandingEdge>(e =>
        {
            e.ToTable("UnderstandingEdges");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SourceNodeId, x.TargetNodeId, x.Relationship });
            e.HasIndex(x => x.Weight);
            e.ToTable(t => t.HasPostgresCheckConstraint(
                "CK_UnderstandingEdges_NoSelfLoop",
                "\"SourceNodeId\" <> \"TargetNodeId\"",
                IsPostgres));
        });

        // ConceptualSchema
        modelBuilder.Entity<ConceptualSchema>(e =>
        {
            e.ToTable("ConceptualSchemas");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Coherence);
            e.HasIndex(x => x.DiscoveryMethod);
        });

        // SchemaMembership (join table)
        modelBuilder.Entity<SchemaMembership>(e =>
        {
            e.ToTable("SchemaMemberships");
            e.HasKey(x => new { x.NodeId, x.SchemaId });
            e.HasOne(x => x.Node)
             .WithMany(n => n.SchemaMemberships)
             .HasForeignKey(x => x.NodeId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Schema)
             .WithMany(s => s.Memberships)
             .HasForeignKey(x => x.SchemaId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // DialecticalSynthesis
        modelBuilder.Entity<DialecticalSynthesis>(e =>
        {
            e.ToTable("DialecticalSyntheses");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.SynthesisNode)
             .WithMany()
             .HasForeignKey(x => x.SynthesisNodeId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.Depth);
        });

        // GraphSnapshot
        modelBuilder.Entity<GraphSnapshot>(e =>
        {
            e.ToTable("GraphSnapshots");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CapturedAt);
        });

        // ── Widget / Embeddable Comments ─────────────────────────────────────

        // CommentSite
        modelBuilder.Entity<CommentSite>(e =>
        {
            e.ToTable("CommentSites");
            e.HasKey(x => x.Id);
            e.Property(x => x.AllowedOrigins).SetPostgresArrayType("text[]", IsPostgres);
            e.HasIndex(x => x.Domain).IsUnique();
            e.HasIndex(x => x.ApiKey).IsUnique();
            e.HasIndex(x => x.OwnerUserId);
        });

        // CommentThread
        modelBuilder.Entity<CommentThread>(e =>
        {
            e.ToTable("CommentThreads");
            e.HasKey(x => x.Id);
            e.Property(x => x.PageUrl).HasMaxLength(2000);
            e.HasIndex(x => new { x.SiteId, x.ThreadSlug }).IsUnique();
            e.HasOne(x => x.Site)
             .WithMany(s => s.Threads)
             .HasForeignKey(x => x.SiteId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ThreadArgument (join table)
        modelBuilder.Entity<ThreadArgument>(e =>
        {
            e.ToTable("ThreadArguments");
            e.HasKey(x => new { x.ThreadId, x.ArgumentId });
            e.HasOne(x => x.Thread)
             .WithMany(t => t.ThreadArguments)
             .HasForeignKey(x => x.ThreadId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Argument)
             .WithMany()
             .HasForeignKey(x => x.ArgumentId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // ThreadContradiction
        modelBuilder.Entity<ThreadContradiction>(e =>
        {
            e.ToTable("ThreadContradictions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SiteId);
            e.HasIndex(x => new { x.ArgumentIdA, x.ArgumentIdB });
            e.HasIndex(x => x.IsResolved);
        });

        // WidgetUsage
        modelBuilder.Entity<WidgetUsage>(e =>
        {
            e.ToTable("WidgetUsages");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SiteId, x.Date }).IsUnique();
        });

        // CommentModerationItem
        modelBuilder.Entity<CommentModerationItem>(e =>
        {
            e.ToTable("CommentModerationItems");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SiteId);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => new { x.SiteId, x.Status });
        });

                // ── Conversation & Journal ────────────────────────────────────────────

                // ConversationRecord
                modelBuilder.Entity<ConversationRecord>(e =>
                {
                    e.ToTable("ConversationRecords");
                    e.HasKey(x => x.Id);
                    e.Property(x => x.UserMessage).IsRequired();
                    e.Property(x => x.AgentResponse).IsRequired();
                    e.Property(x => x.InputTokens);
                    e.Property(x => x.OutputTokens);
                    e.Property(x => x.TotalTokens);
                    e.HasIndex(x => x.UserId);
                    e.HasIndex(x => x.SessionId);
                    e.HasIndex(x => x.Timestamp);
                    e.HasIndex(x => new { x.UserId, x.SessionId, x.Timestamp });
                });

                // JournalEntry
                modelBuilder.Entity<JournalEntry>(e =>
                {
                    e.ToTable("JournalEntries");
                    e.HasKey(x => x.Id);
                    e.Property(x => x.Title).IsRequired().HasMaxLength(500);
                    e.Property(x => x.Content).IsRequired();
                    e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(50);
                    e.Property(x => x.SourceTurnIdsJson).HasColumnName("SourceTurnIds");
                    e.HasIndex(x => x.CreatedAt);
                    e.HasIndex(x => x.Kind);
                    e.HasIndex(x => x.IsShared);
                });
    }
}
