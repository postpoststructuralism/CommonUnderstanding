using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CommonUnderstanding.Data;
using CommonUnderstanding.Models;
using CommonUnderstanding.Models.Social;
using CommonUnderstanding.Services;
using CommonUnderstanding.Services.Provenance;
using CommonUnderstanding.Services.Social;
using System.Security.Claims;
using System.Text.Json;

namespace CommonUnderstanding.Controllers;

[Authorize]
public class ArgumentController : Controller
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> AnalysisGates = new();
    private readonly ApplicationDbContext _db;
    private readonly ArgumentDecompositionService _decompositionService;
    private readonly LogicalValidationService _validationService;
    private readonly AdjudicationEngine _adjudicationEngine;
    private readonly EvidenceClassificationService _evidenceClassifier;
    private readonly ISourceTrustService _sourceTrustService;
    private readonly IEvidenceMatchingService _evidenceMatchingService;
    private readonly ILiteratureCorpusService _literatureCorpusService;
    private readonly ILiteratureProvider _literatureProvider;
    private readonly OpenLibraryBookSearch _bookSearch;
    private readonly IConfiguration _configuration;
    private readonly StakeholderService _stakeholderService;
    private readonly DecisionSupportService _decisionSupportService;
    private readonly ComparativeAnalysisService _comparativeAnalysisService;
    private readonly ArgumentSensemakingService _sensemakingService;
    private readonly FollowUpArgumentService _followUpArgumentService;
    private readonly ILogger<ArgumentController> _logger;

    public ArgumentController(
        ApplicationDbContext db,
        ArgumentDecompositionService decompositionService,
        LogicalValidationService validationService,
        AdjudicationEngine adjudicationEngine,
        EvidenceClassificationService evidenceClassifier,
        ISourceTrustService sourceTrustService,
        IEvidenceMatchingService evidenceMatchingService,
        ILiteratureCorpusService literatureCorpusService,
        ILiteratureProvider literatureProvider,
        OpenLibraryBookSearch bookSearch,
        IConfiguration configuration,
        StakeholderService stakeholderService,
        DecisionSupportService decisionSupportService,
        ComparativeAnalysisService comparativeAnalysisService,
        ArgumentSensemakingService sensemakingService,
        FollowUpArgumentService followUpArgumentService,
        ILogger<ArgumentController> logger)
    {
        _db = db;
        _decompositionService = decompositionService;
        _validationService = validationService;
        _adjudicationEngine = adjudicationEngine;
        _evidenceClassifier = evidenceClassifier;
        _sourceTrustService = sourceTrustService;
        _evidenceMatchingService = evidenceMatchingService;
        _literatureCorpusService = literatureCorpusService;
        _literatureProvider = literatureProvider;
        _bookSearch = bookSearch;
        _configuration = configuration;
        _stakeholderService = stakeholderService;
        _decisionSupportService = decisionSupportService;
        _comparativeAnalysisService = comparativeAnalysisService;
        _sensemakingService = sensemakingService;
        _followUpArgumentService = followUpArgumentService;
        _logger = logger;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Lists all submitted arguments with optional filtering.
    /// </summary>
    public async Task<IActionResult> Index(string? status, string? recommendation, string? sort)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var query = _db.Arguments
            .Include(a => a.AdjudicationSummary)
            .Where(a => a.SubmittedBy == userId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(status) && Enum.TryParse<ArgumentStatus>(status, out var statusEnum))
            query = query.Where(a => a.Status == statusEnum);

        if (!string.IsNullOrEmpty(recommendation) && Enum.TryParse<DecisionRecommendation>(recommendation, out var recEnum))
            query = query.Where(a => a.AdjudicationSummary != null && a.AdjudicationSummary.Recommendation == recEnum);

        query = sort == "confidence"
            ? query.OrderByDescending(a => a.AdjudicationSummary != null ? (double?)a.AdjudicationSummary.OverallConfidence : null)
            : query.OrderByDescending(a => a.CreatedAt);

        ViewBag.Status = status;
        ViewBag.Recommendation = recommendation;
        ViewBag.Sort = sort;

        return View(await query.ToListAsync());
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/Submit
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<IActionResult> Submit(Guid? parentSocialArgumentId, int? parentArgumentId)
    {
        SocialArgument? parent = null;
        if (parentSocialArgumentId.HasValue)
        {
            parent = await _db.SocialArguments
                .AsNoTracking()
                .FirstOrDefaultAsync(argument => argument.Id == parentSocialArgumentId && argument.IsPublic);
        }
        else if (parentArgumentId.HasValue)
        {
            parent = await _db.SocialArguments
                .AsNoTracking()
                .FirstOrDefaultAsync(argument => argument.SourceArgumentId == parentArgumentId && argument.IsPublic);
        }

        if ((parentSocialArgumentId.HasValue || parentArgumentId.HasValue) && parent == null)
            return NotFound();

        return View(new ArgumentSubmitModel
        {
            ParentSocialArgumentId = parent?.Id,
            ParentTitle = parent?.Title
        });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/Submit
    // ─────────────────────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(ArgumentSubmitModel model, CancellationToken cancellationToken)
    {
        SocialArgument? parent = null;
        if (model.ParentSocialArgumentId.HasValue)
        {
            parent = await _db.SocialArguments
                .AsNoTracking()
                .FirstOrDefaultAsync(argument => argument.Id == model.ParentSocialArgumentId && argument.IsPublic, cancellationToken);
            if (parent == null)
                ModelState.AddModelError(string.Empty, "The contribution you are responding to is no longer available.");
            else
                model.ParentTitle = parent.Title;
        }

        if (!ModelState.IsValid)
            return View(model);

        // Generate a working title from the first sentence / 80 chars until AI replaces it
        var rawText = model.ArgumentText.Trim();
        var firstSentenceEnd = rawText.IndexOfAny(new[] { '.', '!', '?' });
        var provisionalTitle = firstSentenceEnd > 0 && firstSentenceEnd <= 120
            ? rawText[..firstSentenceEnd].Trim()
            : rawText[..Math.Min(80, rawText.Length)].Trim();
        if (provisionalTitle.Length > 100)
            provisionalTitle = provisionalTitle[..97] + "…";

        if (model.ParentSocialArgumentId.HasValue)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return Challenge();

            try
            {
                var response = new SocialArgument
                {
                    Title = provisionalTitle,
                    WarrantText = rawText,
                    ClaimPropositionId = parent!.ClaimPropositionId,
                    UserId = userId,
                    IsPublic = true,
                    Tags = parent.Tags,
                    SchwartzValues = parent.SchwartzValues
                };

                await _followUpArgumentService.CreateFollowUpArgumentAsync(
                    parent.Id, response, userId, cancellationToken);
                return RedirectToAction("Detail", "SocialView", new { id = response.Id });
            }
            catch (ArgumentException exception)
            {
                ModelState.AddModelError(string.Empty, exception.Message);
                return View(model);
            }
            catch (UnauthorizedAccessException exception)
            {
                ModelState.AddModelError(string.Empty, exception.Message);
                return View(model);
            }
            catch (InvalidOperationException exception)
            {
                ModelState.AddModelError(string.Empty, exception.Message);
                return View(model);
            }
        }

        var argument = new Argument
        {
            Title = provisionalTitle,
            RawText = rawText,
            SubmittedBy = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Status = ArgumentStatus.Draft
        };

        _db.Arguments.Add(argument);
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(Analyze), new { id = argument.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sensemake(
        [FromBody] ArgumentSensemakingRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Messages.Count == 0 || request.Messages.Count > 20)
            return BadRequest(new { error = "Please send between 1 and 20 conversation messages." });

        if (request.Messages.Any(message =>
                string.IsNullOrWhiteSpace(message.Content) || message.Content.Length > 4000))
            return BadRequest(new { error = "Each message must be between 1 and 4,000 characters." });

        try
        {
            var messages = request.Messages
                .Select(message => new ArgumentSensemakingMessage(message.Role, message.Content))
                .ToList();
            var result = await _sensemakingService.ContinueAsync(
                messages,
                request.CurrentDraft,
                cancellationToken);

            return Json(result);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Argument sense-making failed for user {UserId}",
                User.FindFirstValue(ClaimTypes.NameIdentifier));
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                error = "The reflection partner is temporarily unavailable. Your notes are still here; please try again."
            });
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/Analyze/{id}
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the streaming analysis page. The actual work happens via the SSE endpoint.
    /// </summary>
    public async Task<IActionResult> Analyze(int id, bool force = false)
    {
        var argument = await OwnedArguments()
            .Include(a => a.Claims)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (argument == null)
            return NotFound();

        // If already decomposed and not a forced re-analysis, go to review screen
        if (argument.Status == ArgumentStatus.Complete && argument.Claims.Any())
            return RedirectToAction(nameof(Review), new { id });

        ViewBag.ArgumentId = id;
        ViewBag.ArgumentTitle = argument.Title;
        ViewBag.ForceReanalyze = force;
        return View();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/AnalyzeStream/{id} — SSE real-time progress
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Server-Sent Events endpoint that performs decomposition and streams
    /// step-by-step progress to the browser in real time.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AnalyzeStream(int id, bool force = false)
    {
        var argument = await OwnedArguments()
            .Include(a => a.Claims)
                .ThenInclude(c => c.Premises)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Syllogisms)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Assumptions)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Qualifiers)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Rebuttals)
            .FirstOrDefaultAsync(a => a.Id == id, HttpContext.RequestAborted);

        if (argument is null)
            return NotFound();

        Response.ContentType = "text/event-stream";
        Response.Headers["Cache-Control"] = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";

        var ct = HttpContext.RequestAborted;

        async Task SendEventAsync(string eventType, object data)
        {
            var json = JsonSerializer.Serialize(data);
            await Response.WriteAsync($"event: {eventType}\ndata: {json}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }

        Task SendDebugAsync(string message, object? details = null)
            => SendEventAsync("debug", new
            {
                timestamp = DateTime.UtcNow,
                message,
                details
            });

        var analysisGate = AnalysisGates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await analysisGate.WaitAsync(0, ct))
            return Conflict();

        try
        {
            await _db.Entry(argument).ReloadAsync(ct);
            await SendDebugAsync("AnalyzeStream started", new { argumentId = id, force });

            await SendDebugAsync("Argument query completed", new { found = argument is not null });

            // If already complete and not a forced re-analysis, just signal done
            if (argument.Status == ArgumentStatus.Complete)
            {
                await SendEventAsync("complete", new { redirectUrl = Url.Action(nameof(Review), new { id }) });
                return new EmptyResult();
            }

            var previousStatus = argument.Status;
            LogWorkflowEvent("analysis_start", argument.Id);
            argument.Status = ArgumentStatus.Decomposing;
            argument.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            LogWorkflowEvent("status_transition", argument.Id,
                fromStatus: previousStatus.ToString(), toStatus: argument.Status.ToString());
            await SendDebugAsync("Argument marked as decomposing", new { argumentId = argument.Id, status = argument.Status.ToString() });

            // ── Step 1-4: Decomposition with real-time progress ──────────────
            // Phase 1: Narrative-style progress messages (not debug "Step N/5")
            await SendEventAsync("progress", new { step = 0, total = 5, label = "Reading what you wrote…" });
            await SendDebugAsync("Starting decomposition service call", new { rawTextLength = argument.RawText?.Length ?? 0 });

            var decomposition = await _decompositionService.DecomposeAsync(
                argument.RawText,
                onProgress: async (label, step, total) =>
                {
                    // Translate internal labels to user-facing narrative
                    var narrativeLabel = label switch
                    {
                        string s when s.Contains("Extracting central claim", StringComparison.OrdinalIgnoreCase)
                            => "Identifying your central claim…",
                        string s when s.Contains("Decomposing argument structure", StringComparison.OrdinalIgnoreCase)
                            => "Looking at your reasoning — mapping out the supporting points…",
                        _ => label
                    };
                    await SendDebugAsync("Decomposition progress callback", new { step, total, label });
                    await SendEventAsync("progress", new { step, total = 5, label = narrativeLabel });
                },
                onDebug: async (message, details) =>
                {
                    await SendDebugAsync(message, details);
                },
                cancellationToken: ct);

            await SendDebugAsync("Decomposition service call completed", new
            {
                claimLength = decomposition.ClaimText?.Length ?? 0,
                premiseCount = decomposition.Premises.Count,
                syllogismCount = decomposition.Syllogisms.Count,
                assumptionCount = decomposition.Assumptions.Count
            });

            // Update title from the extracted claim now that we have it
            if (!string.IsNullOrWhiteSpace(decomposition.ClaimText))
            {
                var claimTitle = decomposition.ClaimText.Length > 300
                    ? decomposition.ClaimText[..297] + "…"
                    : decomposition.ClaimText;
                argument.Title = claimTitle;
                await _db.SaveChangesAsync(ct);
                await SendDebugAsync("Saved claim title", new { titleLength = claimTitle.Length });
                await SendEventAsync("title", new { title = claimTitle });
            }

            // ── Step 3: Fallacy detection ────────────────────────────────────
            await SendEventAsync("progress", new { step = 3, total = 5, label = "Checking your reasoning for logical gaps…" });
            await SendDebugAsync("Starting validation service call");
            var validation = await _validationService.ValidateAsync(decomposition, argument.RawText, ct);
            await SendDebugAsync("Validation service call completed", new
            {
                fallacyCount = validation.FallaciesDetected.Count,
                syllogismValidationCount = validation.SyllogismValidations.Count,
                overallFormValid = validation.OverallFormValid
            });

            // ── Step 4: Persisting results ───────────────────────────────────
            await SendEventAsync("progress", new { step = 4, total = 5, label = "Saving your argument structure…" });
            await SendDebugAsync("Persisting decomposition results");
            await PersistDecompositionAsync(argument, decomposition, validation);

            // ── Step 5: Adjudication + detailed narrative ────────────────────
            await SendEventAsync("progress", new { step = 5, total = 5, label = "Checking how your argument connects to the map…" });
            await SendDebugAsync("Starting adjudication service call");
            await _adjudicationEngine.AdjudicateAsync(
                argument.Id,
                onDebug: async (message, details) =>
                {
                    await SendDebugAsync(message, details);
                },
                cancellationToken: ct);
            await SendDebugAsync("Adjudication service call completed", new { argumentId = argument.Id });

            argument.Status = ArgumentStatus.Complete;
            argument.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            LogWorkflowEvent("status_transition", argument.Id,
                fromStatus: ArgumentStatus.Decomposing.ToString(), toStatus: argument.Status.ToString());

            // ── Done ─────────────────────────────────────────────────────────
            // Phase 1: Redirect to review-before-publish, then to "what changed"
            await SendDebugAsync("AnalyzeStream completed successfully", new { redirectId = id });
            LogWorkflowEvent("analysis_complete", argument.Id);
            await SendEventAsync("complete", new { redirectUrl = Url.Action(nameof(Review), new { id }) });
        }
        catch (OperationCanceledException)
        {
            LogWorkflowEvent("analysis_cancel", id);
        }
        catch (Exception ex)
        {
            LogWorkflowEvent("analysis_fail", id);

            // Reset status so user can retry
            var arg = await OwnedArguments().FirstOrDefaultAsync(argument => argument.Id == id);
            if (arg?.Status == ArgumentStatus.Decomposing)
            {
                var previousStatus = arg.Status;
                arg.Status = ArgumentStatus.Draft;
                await _db.SaveChangesAsync();
                LogWorkflowEvent("status_transition", arg.Id,
                    fromStatus: previousStatus.ToString(), toStatus: arg.Status.ToString());
            }

            try
            {
                await SendDebugAsync("AnalyzeStream failed", new { exception = ex.Message, argumentId = id });
                await SendEventAsync("error", new { message = $"AI decomposition failed: {ex.Message}" });
            }
            catch { /* client already gone */ }
        }
        finally
        {
            analysisGate.Release();
        }

        return new EmptyResult();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/WhatChanged/{id}  — Phase 1: "what changed" screen
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the map delta caused by the user's contribution — what new
    /// propositions were created, what existing ones were strengthened or
    /// contested, and what the strongest opposing view is.
    /// </summary>
    public async Task<IActionResult> WhatChanged(int id)
    {
        var argument = await OwnedArguments()
            .Include(a => a.Claims)
                .ThenInclude(c => c.Premises)
            .Include(a => a.AdjudicationSummary)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (argument == null)
            return NotFound();

        if (argument.Status != ArgumentStatus.Complete)
            return RedirectToAction(nameof(Analyze), new { id });

        var claim = argument.Claims.FirstOrDefault();
        var premises = claim?.Premises.OrderBy(p => p.SortOrder).ToList() ?? new();

        // Build the "what changed" view model
        var model = new WhatChangedViewModel
        {
            ArgumentId = id,
            ArgumentTitle = argument.Title,
            ClaimText = claim?.Text ?? argument.Title,

            // New propositions: all premises from this argument
            NewPropositions = premises.Select(p => new WhatChangedProposition
            {
                Text = p.Text,
                ConfidenceScore = p.ConfidenceScore,
                Status = p.Status.ToString()
            }).ToList(),

            // Existing propositions strengthened/contested: query the graph
            StrengthenedPropositions = new List<WhatChangedProposition>(),
            ContestedPropositions = new List<WhatChangedProposition>(),
            NewQuestions = new List<string>(),
            StrongestOpposingView = null
        };

        // Query the Common Understanding graph for related propositions
        try
        {
            var graphNodes = await _db.CommonUnderstandingNodes
                .OrderByDescending(n => n.Confidence)
                .ToListAsync();

            foreach (var premise in premises)
            {
                var normalizedKey = NormalizeKeyForComparison(premise.Text);
                var relatedNodes = graphNodes
                    .Where(n => n.NormalizedKey != null &&
                           (n.NormalizedKey.Contains(normalizedKey[..Math.Min(30, normalizedKey.Length)]) ||
                            normalizedKey.Contains(n.NormalizedKey[..Math.Min(30, n.NormalizedKey.Length)])))
                    .Where(n => n.ArgumentIdsJson != null && !n.ArgumentIdsJson.Contains(id.ToString()))
                    .ToList();

                foreach (var node in relatedNodes)
                {
                    if (node.Confidence >= 0.6)
                    {
                        model.StrengthenedPropositions.Add(new WhatChangedProposition
                        {
                            Text = node.Text,
                            ConfidenceScore = node.Confidence,
                            Status = node.Status.ToString(),
                            NodeId = node.Id
                        });
                    }
                    else if (node.Confidence < 0.4)
                    {
                        model.ContestedPropositions.Add(new WhatChangedProposition
                        {
                            Text = node.Text,
                            ConfidenceScore = node.Confidence,
                            Status = node.Status.ToString(),
                            NodeId = node.Id
                        });
                    }
                }
            }

            // Deduplicate
            model.StrengthenedPropositions = model.StrengthenedPropositions
                .GroupBy(p => p.Text)
                .Select(g => g.First())
                .Take(5)
                .ToList();
            model.ContestedPropositions = model.ContestedPropositions
                .GroupBy(p => p.Text)
                .Select(g => g.First())
                .Take(5)
                .ToList();

            // New questions: surfaced assumptions from the claim
            if (claim?.Assumptions != null)
            {
                foreach (var assumption in claim.Assumptions)
                {
                    model.NewQuestions.Add(assumption.Text);
                }
            }

            // Strongest opposing view: find a contested node with low confidence
            var opposingNode = graphNodes
                .Where(n => n.Status == PropositionStatus.Contested && n.Confidence < 0.5)
                .OrderBy(n => n.Confidence)
                .FirstOrDefault();

            if (opposingNode != null)
            {
                model.StrongestOpposingView = opposingNode.Text;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not fully build WhatChanged view for argument {Id}", id);
        }

        return View(model);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/Review/{id}  — Phase 1: review-before-publish
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Shows the extracted claim and premises for user review before publishing.
    /// The user can confirm or edit the AI's extraction.
    /// </summary>
    public async Task<IActionResult> Review(int id)
    {
        var argument = await OwnedArguments()
            .Include(a => a.Claims)
                .ThenInclude(c => c.Premises)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Assumptions)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (argument == null)
            return NotFound();

        if (argument.Status != ArgumentStatus.Complete)
            return RedirectToAction(nameof(Analyze), new { id });

        var claim = argument.Claims.FirstOrDefault();
        var model = new ReviewViewModel
        {
            ArgumentId = id,
            ClaimText = claim?.Text ?? argument.Title,
            ClaimType = claim?.ClaimType ?? "empirical",
            WikipediaFirstPass = WikipediaFirstPassResult.FromStorage(claim?.WikipediaFirstPassJson),
            Premises = claim?.Premises.OrderBy(p => p.SortOrder)
                .Select(p => new ReviewPremise { Id = p.Id, Text = p.Text })
                .ToList() ?? new()
        };

        return View(model);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/Review/{id}  — Phase 1: confirm or edit extraction
    // ─────────────────────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id, ReviewViewModel model)
    {
        var argument = await OwnedArguments()
            .Include(candidate => candidate.Claims)
                .ThenInclude(claim => claim.Premises)
            .FirstOrDefaultAsync(candidate => candidate.Id == id);
        if (argument == null)
            return NotFound();

        if (argument.Status != ArgumentStatus.Complete)
            return RedirectToAction(nameof(Analyze), new { id });

        var claim = argument.Claims.FirstOrDefault();
        if (claim == null || string.IsNullOrWhiteSpace(model.ClaimText))
            return BadRequest();

        if (model.Action != "publish" && model.Action != "edit")
            return BadRequest();

        if (model.Action == "edit" || model.Action == "publish")
        {
            var analysisTextChanged = claim.Text != model.ClaimText.Trim();
            claim.Text = model.ClaimText.Trim();
            argument.Title = model.ClaimText.Length > 300
                ? model.ClaimText[..297] + "…"
                : model.ClaimText.Trim();

            if (model.Premises != null)
            {
                foreach (var editedPremise in model.Premises)
                {
                    var existing = claim.Premises.FirstOrDefault(p => p.Id == editedPremise.Id);
                    if (existing != null && !string.IsNullOrWhiteSpace(editedPremise.Text))
                    {
                        analysisTextChanged |= existing.Text != editedPremise.Text.Trim();
                        existing.Text = editedPremise.Text.Trim();
                    }
                }
            }

            if (analysisTextChanged)
                claim.WikipediaFirstPassJson = null;

            await _db.SaveChangesAsync();
        }

        if (model.Action != "publish" && model.Action != "edit")
            return BadRequest();

        claim.Text = model.ClaimText.Trim();
        argument.Title = model.ClaimText.Length > 300
            ? model.ClaimText[..297] + "…"
            : model.ClaimText.Trim();
        await _db.SaveChangesAsync();

        LogWorkflowEvent("review", id, action: model.Action,
            reviewerId: User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (model.Action == "publish")
            return await PublishReviewedArgumentAsync(argument, claim, User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        return RedirectToAction(nameof(Review), new { id });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/View/{id}
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<IActionResult> View(
        int id,
        string? tab = null,
        int? propositionId = null,
        string? findingKey = null,
        string? returnUrl = null)
    {
        var argument = await OwnedArguments()
            .AsSplitQuery()
            .Include(a => a.Claims)
                .ThenInclude(c => c.Premises)
                    .ThenInclude(p => p.EvidenceItems)
                        .ThenInclude(e => e.Source)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Syllogisms)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Assumptions)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Qualifiers)
            .Include(a => a.Claims)
                .ThenInclude(c => c.Rebuttals)
            .Include(a => a.AdjudicationSummary)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (argument == null)
            return NotFound();

        ViewBag.InitialTab = tab;
        ViewBag.InitialPropositionId = propositionId;
        ViewBag.FindingKey = findingKey;
        ViewBag.ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;

        var propositions = argument.Claims
            .SelectMany(c => c.Premises)
            .ToDictionary(p => p.Id);

        var pendingSuggestions = await _db.EvidenceMatchSuggestions
            .AsNoTracking()
            .Where(s => propositions.Keys.Contains(s.PropositionId) &&
                        s.Proposition!.Claim!.Argument!.SubmittedBy == User.FindFirstValue(ClaimTypes.NameIdentifier) &&
                        s.Status == EvidenceMatchStatus.Pending)
            .Select(s => new EvidenceMatchSuggestion
            {
                Id = s.Id,
                PropositionId = s.PropositionId,
                Direction = s.Direction,
                Status = s.Status,
                ClassificationConfidence = s.ClassificationConfidence,
                Rationale = s.Rationale,
                SuggestedTier = s.SuggestedTier,
                EvidenceCorpusEntry = new EvidenceCorpusEntry
                {
                    Title = s.EvidenceCorpusEntry!.Title,
                    Source = new Source
                    {
                        Name = s.EvidenceCorpusEntry.Source!.Name,
                        VerificationStatus = s.EvidenceCorpusEntry.Source.VerificationStatus,
                        ReliabilityScore = s.EvidenceCorpusEntry.Source.ReliabilityScore
                    }
                }
            })
            .ToListAsync();

        foreach (var suggestion in pendingSuggestions
            .GroupBy(suggestion => suggestion.PropositionId)
            .SelectMany(group => group
                .OrderByDescending(suggestion => suggestion.ClassificationConfidence)
                .Take(3)))
            propositions[suggestion.PropositionId].EvidenceMatchSuggestions.Add(suggestion);

        // Load stakeholder data for the positions panel
        ViewBag.StakeholderPositions = await _stakeholderService.GetPositionsForArgumentAsync(id);
        ViewBag.StakeholderConsensus = await _stakeholderService.GetConsensusAsync(id);

        // Pre-load decision support for the Decision tab (no LLM — pure calculation)
        try
        {
            ViewBag.DecisionSupport = await _decisionSupportService.GenerateAsync(id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Decision support pre-load skipped for argument {Id}", id);
        }

        return View(argument);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET|POST /Argument/AddEvidence
    // ─────────────────────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> SearchEvidenceReferences(string? query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 3 || query.Length > 200)
            return BadRequest();

        try
        {
            IReadOnlyList<LiteratureRecord> books;
            IReadOnlyList<LiteratureRecord> works;
            try
            {
                books = await _bookSearch.SearchAsync(query.Trim(), ct);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Book lookup failed");
                books = [];
            }
            try
            {
                works = await _literatureProvider.SearchAsync(query.Trim(), null, ct);
            }
            catch (HttpRequestException ex) when (books.Count > 0)
            {
                _logger.LogWarning(ex, "Crossref lookup failed; showing book results only");
                works = [];
            }
            var results = books.Concat(works).Take(20);
            return Json(results.Select(record => new
            {
                record.Title,
                record.Authors,
                record.CoverUrl,
                record.PublicationYear,
                record.SourceName,
                record.DOI,
                record.Uri
            }));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Reference lookup failed");
            return StatusCode(502, new { error = "Reference lookup is temporarily unavailable." });
        }
    }

    [HttpGet]
    public async Task<IActionResult> AddEvidence(
        int argumentId,
        int propositionId,
        string? findingKey = null,
        string? returnUrl = null,
        CancellationToken ct = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
            return NotFound();

        var context = await _db.Propositions
            .AsNoTracking()
            .Where(proposition =>
                proposition.Id == propositionId &&
                proposition.Claim!.ArgumentId == argumentId &&
                proposition.Claim.Argument!.SubmittedBy == userId)
            .Select(proposition => new AddEvidencePageModel
            {
                ArgumentId = argumentId,
                ArgumentTitle = proposition.Claim!.Argument!.Title,
                PropositionId = proposition.Id,
                PropositionText = proposition.Text,
                FindingKey = findingKey,
                ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null
            })
            .FirstOrDefaultAsync(ct);

        if (context == null)
            return NotFound();

        return View(context);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddEvidence(AddEvidenceModel model)
    {
        if (!ModelState.IsValid)
            return RedirectToAction(nameof(View), new { id = model.ArgumentId });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
            return NotFound();

        var proposition = await _db.Propositions
            .Include(p => p.Claim)
            .ThenInclude(claim => claim!.Argument)
            .FirstOrDefaultAsync(p => p.Id == model.PropositionId
                && p.Claim!.ArgumentId == model.ArgumentId
                && p.Claim.Argument!.SubmittedBy == userId);

        if (proposition == null)
            return NotFound();

        // Auto-classify if the user left the tier at default (T5) and direction neutral
        var tier = model.Tier;
        var direction = model.Direction;
        if (model.AutoClassify)
        {
            try
            {
                var classification = await _evidenceClassifier.ClassifyAsync(
                    model.Citation, proposition.Text);
                tier = classification.Tier;
                direction = classification.Direction;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Auto-classification failed; using user-supplied values");
            }
        }

        var citation = model.Citation.Trim();
        var sourceUri = ResolveEvidenceSourceUri(citation, model.SourceUri);

        var item = new EvidenceItem
        {
            PropositionId = model.PropositionId,
            Citation = citation,
            SourceUri = string.IsNullOrWhiteSpace(sourceUri) ? null : sourceUri.Trim(),
            DOI = string.IsNullOrWhiteSpace(model.DOI) ? null : model.DOI.Trim(),
            Tier = tier,
            Direction = direction,
            EffectSize = model.EffectSize,
            SampleSize = model.SampleSize,
            ReplicationStatus = model.ReplicationStatus,
            PublicationYear = model.PublicationYear,
            AddedBy = model.AddedBy?.Trim()
        };

        item.Source = await _sourceTrustService.ResolveAsync(
            model.SourceName,
            item.SourceUri,
            cancellationToken: HttpContext.RequestAborted);

        _db.EvidenceItems.Add(item);
        proposition.EvidenceCount += 1;
        await _db.SaveChangesAsync();

        // Full adjudication pass — updates all proposition confidences + AdjudicationSummary
        await _adjudicationEngine.AdjudicateAsync(model.ArgumentId);

        if (Url.IsLocalUrl(model.ReturnUrl))
            return LocalRedirect(model.ReturnUrl);

        return RedirectToAction(nameof(View), new { id = model.ArgumentId, tab = "evidence", propositionId = model.PropositionId });
    }

    internal static string? ResolveEvidenceSourceUri(string citation, string? sourceUri)
    {
        if (!string.IsNullOrWhiteSpace(sourceUri))
            return sourceUri.Trim();

        return Uri.TryCreate(citation, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? citation
            : null;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SuggestEvidence(int argumentId, int propositionId)
    {
        if (!await UserOwnsPropositionAsync(argumentId, propositionId))
            return NotFound();

        if (!_configuration.GetValue<bool>("Provenance:Enabled"))
        {
            TempData["CitationWarning"] = "Citation search is disabled. Set Provenance:Enabled to true and configure at least one tracked topic.";
            return RedirectToAction(nameof(View), new { id = argumentId });
        }

        var topics = _configuration.GetSection("Provenance:TrackedTopics").Get<string[]>() ?? [];
        if (!topics.Any(topic => !string.IsNullOrWhiteSpace(topic)))
        {
            TempData["CitationWarning"] = "Citation search has no tracked topics. Add at least one Provenance:TrackedTopics entry and restart the app.";
            return RedirectToAction(nameof(View), new { id = argumentId });
        }

        try
        {
            if (!await _db.EvidenceCorpusEntries.AnyAsync(HttpContext.RequestAborted))
            {
                await _literatureCorpusService.RefreshAsync(HttpContext.RequestAborted);
            }

            var added = await _evidenceMatchingService.SuggestForPropositionAsync(
                propositionId,
                HttpContext.RequestAborted);

            TempData[added > 0 ? "CitationInfo" : "CitationWarning"] = added > 0
                ? $"Found {added} citation suggestion{(added == 1 ? string.Empty : "s")}. Review them under the premise below."
                : "No relevant citations were found in the configured literature corpus for this premise.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Citation search failed for proposition {PropositionId}.", propositionId);
            TempData["CitationError"] = "Citation search could not complete. Check the application logs and provenance provider configuration.";
        }

        return RedirectToAction(nameof(View), new { id = argumentId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewEvidenceSuggestion(int argumentId, long suggestionId, bool confirm)
    {
        if (!await UserOwnsSuggestionAsync(argumentId, suggestionId))
            return NotFound();

        var affectedArgumentId = await _evidenceMatchingService.ReviewAsync(
            suggestionId,
            confirm,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            HttpContext.RequestAborted);

        if (affectedArgumentId != argumentId)
            return NotFound();

        return RedirectToAction(nameof(View), new { id = argumentId });
    }

    private async Task<bool> UserOwnsPropositionAsync(int argumentId, int propositionId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await _db.Propositions.AnyAsync(
            proposition => proposition.Id == propositionId
                && proposition.Claim != null
                && proposition.Claim.ArgumentId == argumentId
                && proposition.Claim.Argument != null
                && proposition.Claim.Argument.SubmittedBy == userId,
            HttpContext.RequestAborted);
    }

    private async Task<bool> UserOwnsSuggestionAsync(int argumentId, long suggestionId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await _db.EvidenceMatchSuggestions.AnyAsync(
            suggestion => suggestion.Id == suggestionId
                && suggestion.Proposition != null
                && suggestion.Proposition.Claim != null
                && suggestion.Proposition.Claim.ArgumentId == argumentId
                && suggestion.Proposition.Claim.Argument != null
                && suggestion.Proposition.Claim.Argument.SubmittedBy == userId,
            HttpContext.RequestAborted);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/RegisterPosition
    // ─────────────────────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterPosition(RegisterPositionModel model)
    {
        if (!ModelState.IsValid)
            return RedirectToAction(nameof(View), new { id = model.ArgumentId });

        if (!await OwnedArguments().AnyAsync(argument => argument.Id == model.ArgumentId))
            return NotFound();

        try
        {
            var stakeholder = await _stakeholderService.RegisterOrGetAsync(
                model.StakeholderName, model.Role, model.Organization);

            await _stakeholderService.RecordPositionAsync(
                stakeholder.Id,
                model.ArgumentId,
                model.Position,
                model.Reasoning,
                isAnonymous: model.IsAnonymous);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record stakeholder position for argument {Id}", model.ArgumentId);
            TempData["Error"] = "Failed to record your position. Please try again.";
        }

        return RedirectToAction(nameof(View), new { id = model.ArgumentId });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/DecisionSupport/{id}
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<IActionResult> DecisionSupport(int id)
    {
        var argument = await OwnedArguments()
            .Include(a => a.AdjudicationSummary)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (argument == null)
            return NotFound();

        try
        {
            var result = await _decisionSupportService.GenerateAsync(id);
            ViewBag.Argument = argument;
            return View(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Decision support generation failed for argument {Id}", id);
            TempData["Error"] = "Failed to generate decision support report.";
            return RedirectToAction(nameof(View), new { id });
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/SubmitInline  — contextual inline contribution
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Accepts an argument submitted inline from a context page (proposition,
    /// graph node, schema, navigator, or map region). Creates a draft argument
    /// and returns JSON with the argument ID and analysis URL for the client
    /// to redirect to.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitInline([FromBody] InlineContributionModel model)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { error = "Please provide at least 30 characters of argument text." });

        var rawText = model.ArgumentText.Trim();
        var firstSentenceEnd = rawText.IndexOfAny(new[] { '.', '!', '?' });
        var provisionalTitle = firstSentenceEnd > 0 && firstSentenceEnd <= 120
            ? rawText[..firstSentenceEnd].Trim()
            : rawText[..Math.Min(80, rawText.Length)].Trim();
        if (provisionalTitle.Length > 100)
            provisionalTitle = provisionalTitle[..97] + "…";

        var argument = new Argument
        {
            Title = provisionalTitle,
            RawText = rawText,
            SubmittedBy = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Status = ArgumentStatus.Draft
        };

        _db.Arguments.Add(argument);
        await _db.SaveChangesAsync();

        _logger.LogInformation(
            "Inline argument {Id} submitted from {ContextType}:{ContextId} ({ContextLabel})",
            argument.Id, model.ContextType, model.ContextId, model.ContextLabel);

        return Json(new
        {
            argumentId = argument.Id,
            analyzeUrl = Url.Action(nameof(Analyze), new { id = argument.Id })
        });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/Delete/{id}
    // ─────────────────────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
            return Unauthorized();

        var argument = await _db.Arguments
            .FirstOrDefaultAsync(candidate => candidate.Id == id && candidate.SubmittedBy == userId);
        if (argument is null)
            return NotFound();

        _db.Arguments.Remove(argument);
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/Publish/{id}  — bridge a Phase 1 argument into the social feed
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Publishes an analysed Phase 1 argument to the social feed by creating (or
    /// re-publishing) a linked public SocialArgument. Idempotent: a second publish
    /// of the same argument re-uses the existing social post via SourceArgumentId.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        if (!await OwnedArguments().AnyAsync(argument => argument.Id == id))
            return NotFound();

        return RedirectToAction(nameof(Review), new { id });
    }

    private async Task<IActionResult> PublishReviewedArgumentAsync(
        Argument argument, CommonUnderstanding.Models.Claim claim, string userId)
    {
        var id = argument.Id;

        // Idempotent: if already published, just route to the feed.
        var existing = await _db.SocialArguments
            .FirstOrDefaultAsync(a => a.SourceArgumentId == id);
        if (existing != null)
        {
            if (!existing.IsPublic)
            {
                existing.IsPublic = true;
                existing.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
            LogWorkflowEvent("publication", id, action: "publish", reviewerId: userId,
                socialArgumentId: existing.Id);
            TempData["Info"] = "This argument is already on the feed.";
            return RedirectToAction(nameof(View), new { id });
        }

        if (string.IsNullOrWhiteSpace(claim.Text))
        {
            TempData["Error"] = "Analyse this argument before publishing — it has no claim yet.";
            return RedirectToAction(nameof(View), new { id });
        }

        var claimProp = new SocialProposition
        {
            Text = claim.Text,
            Type = SocialPropositionType.Claim,
            UserId = userId,
            IsAIGenerated = true,
            IsConfirmed = true
        };
        _db.SocialPropositions.Add(claimProp);
        await _db.SaveChangesAsync();

        var social = new SocialArgument
        {
            Title = argument.Title,
            ClaimPropositionId = claimProp.Id,
            WarrantText = argument.RawText,
            UserId = userId,
            SourceArgumentId = id,
            IsPublic = true,
            Tags = string.IsNullOrWhiteSpace(claim.ClaimType)
                ? Array.Empty<string>()
                : new[] { claim.ClaimType! }
        };
        _db.SocialArguments.Add(social);
        await _db.SaveChangesAsync();

        LogWorkflowEvent("publication", id, action: "publish", reviewerId: userId,
            socialArgumentId: social.Id);

        TempData["Info"] = "Published to the social feed.";
        return RedirectToAction(nameof(View), new { id });
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/Compare
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<IActionResult> Compare(int? argumentAId = null, int? argumentBId = null)
    {
        var arguments = await OwnedArguments()
            .Include(a => a.AdjudicationSummary)
            .Where(a => a.Status == ArgumentStatus.Complete)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        ViewBag.RecentComparisons = await _db.ArgumentComparisons
            .Include(c => c.ArgumentA)
            .Include(c => c.ArgumentB)
            .Where(comparison => comparison.ArgumentA!.SubmittedBy == userId
                && comparison.ArgumentB!.SubmittedBy == userId)
            .OrderByDescending(c => c.CreatedAt)
            .Take(10)
            .ToListAsync();

        ViewBag.ArgumentAId = argumentAId;
        ViewBag.ArgumentBId = argumentBId;

        return View(arguments);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  POST /Argument/Compare
    // ─────────────────────────────────────────────────────────────────────────

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Compare(int argumentAId, int argumentBId)
    {
        if (argumentAId == argumentBId)
        {
            TempData["Error"] = "Please select two different arguments to compare.";
            return RedirectToAction(nameof(Compare));
        }

        var ownedArgumentIds = await OwnedArguments()
            .Where(argument => argument.Id == argumentAId || argument.Id == argumentBId)
            .Select(argument => argument.Id)
            .ToListAsync();
        if (ownedArgumentIds.Count != 2)
            return NotFound();

        try
        {
            var comparison = await _comparativeAnalysisService.CompareAsync(
                argumentAId, argumentBId, HttpContext.RequestAborted);
            return RedirectToAction(nameof(CompareView), new { id = comparison.Id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Comparative analysis failed for arguments {A} and {B}", argumentAId, argumentBId);
            TempData["Error"] = "Comparison analysis failed. Please ensure both arguments have been fully analysed.";
            return RedirectToAction(nameof(Compare));
        }
    }


    // ─────────────────────────────────────────────────────────────────────────
    //  GET /Argument/CompareView/{id}
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<IActionResult> CompareView(int id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var comparison = await _db.ArgumentComparisons
            .Include(c => c.ArgumentA)
                .ThenInclude(a => a.AdjudicationSummary)
            .Include(c => c.ArgumentB)
                .ThenInclude(a => a.AdjudicationSummary)
            .FirstOrDefaultAsync(c => c.Id == id
                && c.ArgumentA!.SubmittedBy == userId
                && c.ArgumentB!.SubmittedBy == userId);

        if (comparison == null)
            return NotFound();

        return View(comparison);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Private helpers
    // ─────────────────────────────────────────────────────────────────────────

    private IQueryable<Argument> OwnedArguments()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return userId is null
            ? _db.Arguments.Where(_ => false)
            : _db.Arguments.Where(argument => argument.SubmittedBy == userId);
    }

    private void LogWorkflowEvent(string eventName, int argumentId, string? action = null,
        string? fromStatus = null, string? toStatus = null, string? reviewerId = null,
        Guid? socialArgumentId = null)
    {
        _logger.LogInformation(
            "Argument workflow {EventName}: actorId={ActorId}, analysisJobId={AnalysisJobId}, requestCorrelationId={RequestCorrelationId}, projectId={ProjectId}, " +
            "sourceSetVersion={SourceSetVersion}, modelVersion={ModelVersion}, " +
            "promptVersion={PromptVersion}, policyVersion={PolicyVersion}, " +
            "reviewerId={ReviewerId}, reviewerAction={ReviewerAction}, " +
            "fromStatus={FromStatus}, toStatus={ToStatus}, publicationAction={PublicationAction}, " +
            "argumentId={ArgumentId}, socialArgumentId={SocialArgumentId}",
            eventName,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            null,
            HttpContext.TraceIdentifier,
            null,
            null,
            null,
            null,
            null,
            reviewerId,
            eventName == "review" ? action : null,
            fromStatus,
            toStatus,
            eventName == "publication" ? action : null,
            argumentId,
            socialArgumentId);
    }

    private async Task PersistDecompositionAsync(
        Argument argument,
        DecompositionResult decomposition,
        ValidationReport validation)
    {
        // Remove any existing claims for this argument (idempotent re-run)
        var existingClaims = await _db.Claims.Where(c => c.ArgumentId == argument.Id).ToListAsync();
        _db.Claims.RemoveRange(existingClaims);

        var claim = new CommonUnderstanding.Models.Claim
        {
            ArgumentId = argument.Id,
            Text = decomposition.ClaimText,
            ClaimType = decomposition.ClaimType,
            WikipediaFirstPassJson = decomposition.WikipediaFirstPass?.ToStorage()
        };
        _db.Claims.Add(claim);
        await _db.SaveChangesAsync(); // Get claim.Id

        // Premises → Propositions
        int sortOrder = 0;
        foreach (var premise in decomposition.Premises)
        {
            // Match a provisional assessment for this premise (if available)
            var assessment = decomposition.ProvisionalAssessments
                .FirstOrDefault(a => a.PremiseText.Equals(premise, StringComparison.OrdinalIgnoreCase))
                ?? decomposition.ProvisionalAssessments
                    .FirstOrDefault(a => premise.Contains(a.PremiseText, StringComparison.OrdinalIgnoreCase)
                                      || a.PremiseText.Contains(premise, StringComparison.OrdinalIgnoreCase));

            _db.Propositions.Add(new Proposition
            {
                ClaimId = claim.Id,
                Text = premise,
                SortOrder = sortOrder++,
                Status = PropositionStatus.Unevaluated,
                ProvisionalAssessment = assessment?.Assessment,
                ProvisionalConfidence = assessment?.Confidence
            });
        }

        // Syllogisms
        sortOrder = 0;
        foreach (var sDto in decomposition.Syllogisms)
        {
            var validationResult = validation.SyllogismValidations
                .FirstOrDefault(v => v.Syllogism == sDto);

            _db.Syllogisms.Add(new Syllogism
            {
                ClaimId = claim.Id,
                MajorPremise = sDto.MajorPremise,
                MinorPremise = sDto.MinorPremise,
                Conclusion = sDto.Conclusion,
                InferenceType = sDto.InferenceType,
                IsValidForm = validationResult?.IsValid ?? true,
                FallaciesDetected = validationResult?.Issues.Any() == true
                    ? string.Join("\n", validationResult.Issues)
                    : null,
                SortOrder = sortOrder++
            });
        }

        // Assumptions
        foreach (var aDto in decomposition.CriticalAssumptions)
        {
            _db.Assumptions.Add(new Assumption
            {
                ClaimId = claim.Id,
                Text = aDto.Text,
                IsCritical = aDto.IsCritical
            });
        }

        // Qualifiers
        foreach (var q in decomposition.Qualifiers)
        {
            _db.Qualifiers.Add(new Qualifier
            {
                ClaimId = claim.Id,
                Text = q
            });
        }

        // Rebuttals
        foreach (var r in decomposition.Rebuttals)
        {
            _db.Rebuttals.Add(new Rebuttal
            {
                ClaimId = claim.Id,
                Text = r.Text,
                Strength = r.Strength
            });
        }

        // Persist fallacy findings into the first affected syllogism's notes
        if (validation.FallaciesDetected.Any())
        {
            var fallacyNotes = string.Join("\n", validation.FallaciesDetected
                .Select(f => $"{f.FallacyName}: {f.Explanation}"));

            var firstSyllogism = await _db.Syllogisms
                .Where(s => s.ClaimId == claim.Id)
                .FirstOrDefaultAsync();

            if (firstSyllogism != null)
                firstSyllogism.FallaciesDetected = (firstSyllogism.FallaciesDetected ?? "") + "\n" + fallacyNotes;
        }

        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Normalizes text for fuzzy comparison against graph nodes.
    /// </summary>
    private static string NormalizeKeyForComparison(string text)
    {
        var normalized = System.Text.RegularExpressions.Regex.Replace(
            text.ToLowerInvariant().Trim(), @"\s+", " ");
        normalized = normalized.TrimEnd('.', ',', ';', ':', '!', '?');
        return normalized.Length > 500 ? normalized[..500] : normalized;
    }
}

// ─────────────────────────────────────────────
//  View models
// ─────────────────────────────────────────────

public class ArgumentSubmitModel
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MinLength(30, ErrorMessage = "Please provide at least 30 characters of argument text.")]
    public string ArgumentText { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.MaxLength(100)]
    public string? SubmittedBy { get; set; }

    public Guid? ParentSocialArgumentId { get; set; }
    public string? ParentTitle { get; set; }
}

public sealed class ArgumentSensemakingRequest
{
    public List<ArgumentSensemakingMessageModel> Messages { get; set; } = new();
    public string? CurrentDraft { get; set; }
}

public sealed class ArgumentSensemakingMessageModel
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = string.Empty;
}

public class RegisterPositionModel
{
    public int ArgumentId { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MaxLength(150)]
    public string StakeholderName { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.MaxLength(100)]
    public string? Role { get; set; }

    [System.ComponentModel.DataAnnotations.MaxLength(150)]
    public string? Organization { get; set; }

    public StakeholderPositionType Position { get; set; } = StakeholderPositionType.Undecided;

    [System.ComponentModel.DataAnnotations.MaxLength(2000)]
    public string? Reasoning { get; set; }

    public bool IsAnonymous { get; set; }
}

public class AddEvidenceModel
{
    public int ArgumentId { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    public int PropositionId { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    public string Citation { get; set; } = string.Empty;

    public string? SourceUri { get; set; }
    public string? SourceName { get; set; }
    public string? DOI { get; set; }
    public EvidenceTier Tier { get; set; } = EvidenceTier.T5_CaseStudy;
    public EvidenceDirection Direction { get; set; } = EvidenceDirection.Supports;
    public double? EffectSize { get; set; }
    public int? SampleSize { get; set; }
    public string? ReplicationStatus { get; set; }
    public int? PublicationYear { get; set; }
    public string? AddedBy { get; set; }
    public bool AutoClassify { get; set; }
    public string? FindingKey { get; set; }
    public string? ReturnUrl { get; set; }
}

public class AddEvidencePageModel
{
    public int ArgumentId { get; set; }
    public string ArgumentTitle { get; set; } = string.Empty;
    public int PropositionId { get; set; }
    public string PropositionText { get; set; } = string.Empty;
    public string? FindingKey { get; set; }
    public string? ReturnUrl { get; set; }
}

// ─────────────────────────────────────────────
//  Phase 1 ViewModels
// ─────────────────────────────────────────────

/// <summary>
/// ViewModel for the "What Changed" screen shown after analysis completes.
/// </summary>
public class WhatChangedViewModel
{
    public int ArgumentId { get; set; }
    public string ArgumentTitle { get; set; } = string.Empty;
    public string ClaimText { get; set; } = string.Empty;

    public List<WhatChangedProposition> NewPropositions { get; set; } = new();
    public List<WhatChangedProposition> StrengthenedPropositions { get; set; } = new();
    public List<WhatChangedProposition> ContestedPropositions { get; set; } = new();
    public List<string> NewQuestions { get; set; } = new();
    public string? StrongestOpposingView { get; set; }
}

public class WhatChangedProposition
{
    public string Text { get; set; } = string.Empty;
    public double ConfidenceScore { get; set; }
    public string Status { get; set; } = string.Empty;
    public int? NodeId { get; set; }
}

/// <summary>
/// ViewModel for the review-before-publish step.
/// </summary>
public class ReviewViewModel
{
    public int ArgumentId { get; set; }
    public string ClaimText { get; set; } = string.Empty;
    public string ClaimType { get; set; } = "empirical";
    public List<ReviewPremise> Premises { get; set; } = new();
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public WikipediaFirstPassResult? WikipediaFirstPass { get; set; }
    public string Action { get; set; } = "publish"; // "publish" or "edit"
}

public class ReviewPremise
{
    public int Id { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// ViewModel for inline contextual argument submission from proposition,
/// graph node, schema, navigator, or map region pages.
/// </summary>
public class InlineContributionModel
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MinLength(30, ErrorMessage = "Please provide at least 30 characters of argument text.")]
    public string ArgumentText { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required]
    public string ContextType { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required]
    public string ContextId { get; set; } = string.Empty;

    public string? ContextLabel { get; set; }
}
