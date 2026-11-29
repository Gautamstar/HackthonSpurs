#requires -Version 7.6
# Offline checks for the UI fixtures; this does not exercise an HTTP server.
$ErrorActionPreference = 'Stop'
$spec = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../docs/api/openapi.json') |
    ConvertFrom-Json -AsHashtable

<#
.SYNOPSIS
Stop validation when an invariant fails.
.PARAMETER condition
Invariant to check.
.PARAMETER message
Diagnostic on failure.
#>
function Require($condition, [string] $message) {
    if (-not $condition) { throw $message }
}

<#
.SYNOPSIS
Resolve a local JSON reference within the loaded OpenAPI document.
.PARAMETER pointer
Local reference beginning with #/.
#>
function Resolve-LocalRef([string] $pointer) {
    Require ($pointer.StartsWith('#/')) "Unexpected external reference: $pointer"
    $node = $spec
    foreach ($part in $pointer.Substring(2).Split('/')) {
        $node = $node[$part]
        Require ($null -ne $node) "Missing reference: $pointer"
    }
    return $node
}

<#
.SYNOPSIS
Validate a fixture against its schema and shared definitions.
.PARAMETER schema
OpenAPI schema fragment.
.PARAMETER value
Example payload to validate.
#>
function Matches-Schema($schema, $value) {
    $root = @{
        '$schema' = 'https://json-schema.org/draft/2020-12/schema'
        components = @{ schemas = $spec.components.schemas }
        allOf = @($schema)
    } | ConvertTo-Json -Depth 100 -Compress
    $json = ConvertTo-Json -InputObject $value -Depth 100 -Compress
    return (Test-Json -Json $json -Schema $root -ErrorAction SilentlyContinue)
}

# Validate references outside response schemas too, including path/header parameters.
$raw = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../docs/api/openapi.json')
foreach ($match in [regex]::Matches($raw, '"\$ref"\s*:\s*"([^"]+)"')) {
    $null = Resolve-LocalRef $match.Groups[1].Value
}
$upload = $spec.paths['/api/documents'].post
$status = $spec.paths['/api/documents/{id}'].get
$result = $spec.paths['/api/documents/{id}/result'].get
$candidates = $spec.paths['/api/documents/{id}/candidates'].get
$reviews = $spec.paths['/api/documents/{id}/reviews'].get
$reviewDetail = $spec.paths['/api/documents/{id}/reviews/{assertionId}'].get
$reviewSave = $spec.paths['/api/documents/{id}/reviews/{assertionId}/decisions'].post
$index = $spec.paths['/api/documents/{id}/index-status'].get
$search = $spec.paths['/api/search'].post
$stats = $spec.paths['/api/search/stats'].get
$chunks = $spec.paths['/api/documents/{id}/chunks'].get
$reindex = $spec.paths['/api/documents/{id}/reindex'].post
$tracker = $spec.paths['/api/product-lines/tracker'].get
$trackerScopes = $spec.paths['/api/product-lines/tracker/scopes'].get
Require ($spec.paths['/api/hs-codes/suggest'].post -and $spec.paths['/api/documents/{id}/original'].get -and $spec.paths['/api/storage/objects/{name}'].delete) 'Missing workspace tools.'
$observations = $spec.paths['/api/documents/{id}/observations'].get
$directory = $spec.paths['/api/workspace/evidence/{collection}'].get
$applicability = $spec.paths['/api/documents/{id}/applicability'].get
$continuation = $spec.paths['/api/workspace/continuation']
$caseRoute = $spec.paths['/api/documents/{id}/proof-case']
$automation = $spec.paths['/api/workspace/automation-summary']
Require ($automation.Count -eq 1 -and $automation.get.responses['200'].headers['Cache-Control'] -and
    $automation.get.responses['401'] -and $automation.get.responses['503']) 'The automation summary must remain private and read-only.'
foreach ($example in $automation.get.responses['200'].content['application/json'].examples.Values) {
    $v = $example.value
    Require ($v.totalDocuments -eq ($v.availableDocuments + $v.partialDocuments + $v.pendingDocuments +
        $v.unavailableDocuments + $v.unclassifiedDocuments)) 'Automation buckets must partition the whole workspace.'
}
Require ($spec.paths.Count -eq 38 -and $caseRoute.get -and $caseRoute.post -and $continuation.get -and $continuation.post -and $applicability -and $directory -and $observations -and $tracker -and $trackerScopes -and $spec.paths['/api/product-lines/{id}/history'].get -and $spec.paths['/api/documents'].get -and $spec.paths['/api/product-lines'].post -and $spec.paths['/api/product-lines/{id}'].get -and $spec.paths['/api/product-lines/{id}/links'].post -and $spec.paths['/api/product-lines/{id}/reliance'].post -and $reviews -and $reviewDetail -and $reviewSave -and $chunks -and $reindex -and $upload -and $status -and $result -and $candidates -and $index -and $search -and $stats) 'Unexpected public routes.'
Require ($upload.parameters[0].name -ceq 'Idempotency-Key' -and $upload.parameters[0].required) 'Missing upload key.'
$ocr = $upload.parameters | Where-Object name -CEQ 'X-OCR-Provider'
Require ($ocr -and !$ocr.required -and $ocr.schema.enum -ccontains 'spur') 'SPUR must be an explicit optional header.'
Require ($upload.requestBody.content['multipart/form-data'].schema.required -contains 'file') 'Missing file part.'
Require ($upload.responses['202'].headers.Location.required) 'Missing status link.'

$cookie = $spec.components.securitySchemes.workspaceCookie
Require ($cookie.in -eq 'cookie' -and $cookie.name -eq 'origin_vault_session') 'Session cookie contract changed.'
Require ($spec.security[0].Contains('workspaceCookie')) 'Session must be required by default.'
$login = $spec.paths['/api/auth/login'].post
$judge = $spec.paths['/api/auth/judge']
Require ($login.Contains('security') -and $login.security.Count -eq 0) 'Login must allow anonymous callers.'
Require ($judge.get.Contains('security') -and $judge.get.security.Count -eq 0 -and $judge.get.responses.Contains('204')) 'Public evaluation availability is optional.'
Require ($judge.post.Contains('security') -and $judge.post.security.Count -eq 0 -and $judge.post.responses.Contains('401') -and $judge.post.responses.Contains('429')) 'Public evaluation must fail closed and throttle entry.'
foreach ($path in $spec.paths.Values) {
    foreach ($verb in 'get','post','patch') {
        $op = $path[$verb]
        if (!$op) { continue }
        if ($op.operationId -notin @('signIn', 'judgeWindow', 'judgeSignIn')) {
            Require (!$op.Contains('security') -and $op.responses.Contains('401')) "Unprotected operation: $($op.operationId)"
        }
        if ($verb -ne 'get') {
            Require (($op.parameters | Where-Object { $_.'$ref' -eq '#/components/parameters/WorkspaceRequest' }) -and
                $op.responses.Contains('403')) "Missing request marker: $($op.operationId)"
        }
    }
}
$account = $spec.paths['/api/auth/me'].get.responses['200'].content['application/json'].examples.sample.value
Require (Matches-Schema $spec.components.schemas.WorkspaceUser $account) 'Invalid user projection.'
$unsafe = $account.Clone()
$unsafe.password = 'not-a-returned-field'
Require (-not (Matches-Schema $spec.components.schemas.WorkspaceUser $unsafe)) 'Credential material allowed in user projection.'
$pinnedClaim = @{linkId='10000000-0000-4000-8000-000000000001';assertionId=('0' * 64);version=3;eligible=$false;restriction='applicability_source_version_changed'}
Require (Matches-Schema $spec.components.schemas.TrackerOriginAuthorization $pinnedClaim) 'A newer review must allow an explicitly ineligible origin claim.'
$pinnedClaim.Remove('version')
Require (-not (Matches-Schema $spec.components.schemas.TrackerOriginAuthorization $pinnedClaim)) 'A claim without its review version cannot express tracker authorization.'
$count = 0
foreach ($op in @($tracker, $trackerScopes)) {
    $media = $op.responses['200'].content['application/json']
    foreach ($case in $media.examples.GetEnumerator()) {
        Require (Matches-Schema $media.schema $case.Value.value) "Invalid tracker example: $($op.operationId) $($case.Key)"
        $count++
    }
}
$partialTracker = $tracker.responses['200'].content['application/json'].examples.allOriginUnknown.value.Clone()
$partialTracker.denominatorComplete = $false
$partialTracker.totalValue = $null
$partialTracker.priorityIndex = $null
$partialTracker.evidenceCoveragePercent = $null
$partialTracker.regionalEvidencePercent = $null
Require (Matches-Schema $spec.components.schemas.PrivateValueTracker $partialTracker) 'Incomplete tracker should allow a compatible known subtotal without a percentage.'
$partialTracker.evidenceCoveragePercent = 20
Require (-not (Matches-Schema $spec.components.schemas.PrivateValueTracker $partialTracker)) 'Incomplete tracker must not claim evidence coverage percentage.'
$partialTracker.evidenceCoveragePercent = $null
$partialTracker.regionalEvidencePercent = 20
Require (-not (Matches-Schema $spec.components.schemas.PrivateValueTracker $partialTracker)) 'Incomplete tracker must not claim demonstrated regional percentage.'
$partialTracker.regionalEvidencePercent = $null
$partialTracker.priorityIndex = 0
Require (-not (Matches-Schema $spec.components.schemas.PrivateValueTracker $partialTracker)) 'Incomplete tracker must not rank a material by value.'
$trackerLine = $tracker.responses['200'].content['application/json'].examples.allOriginUnknown.value.lines[0].Clone()
$pointer = $trackerLine.observation.Clone()
$pointer.Remove('sourceFingerprint')
Require (-not (Matches-Schema $spec.components.schemas.TrackerObservation $pointer)) 'A navigation pointer must bind its publication fingerprint.'
$trackerLine.observation = $null
Require (-not (Matches-Schema $spec.components.schemas.TrackerInput $trackerLine)) 'Unavailable tracker navigation needs an explanatory reason.'
$trackerLine.observationIssue = 'observation_ambiguous'
Require (Matches-Schema $spec.components.schemas.TrackerInput $trackerLine) 'Ambiguous tracker navigation preserves the native cited row.'
$pin = $observations.parameters | Where-Object name -CEQ 'sourceFingerprint'
Require ($pin -and (Matches-Schema $pin.schema ('a' * 64)) -and !(Matches-Schema $pin.schema ('A' * 64))) 'An optional observation fingerprint must be lowercase and complete.'
Require (-not (Matches-Schema $spec.components.schemas.TrackerHsHint @{value='8479.90'})) 'A documentary HS hint requires the exact source citation.'
$ocrLabel = $observations.responses['200'].content['application/json'].examples.readableLoneLabel.value.items[0]
Require (Matches-Schema $spec.components.schemas.ObservedRow $ocrLabel) 'A fully located lone OCR label should disclose unavailable value.'
$headingOnly = $ocrLabel.Clone()
$headingOnly.kind = 'header'
Require (-not (Matches-Schema $spec.components.schemas.ObservedRow $headingOnly)) 'Headings cannot expose an unavailable value.'
$fakeValue = $ocrLabel.unavailableValue.Clone()
$fakeValue.value = 'GUESSED'
Require (-not (Matches-Schema $spec.components.schemas.ObservedUnavailableValue $fakeValue)) 'A label disclosure cannot carry a value.'
$typedLabel = $ocrLabel.unavailableValue.Clone()
$typedLabel.field = 'partId'
Require (-not (Matches-Schema $spec.components.schemas.ObservedUnavailableValue $typedLabel)) 'A standalone title or homonym cannot be assigned a field.'
foreach ($op in @($caseRoute.get, $caseRoute.post, $continuation.get, $continuation.post, $applicability, $directory, $automation.get, $observations, $upload, $status, $result, $candidates, $reviews, $reviewDetail, $reviewSave, $index, $search, $stats, $chunks, $reindex)) {
    foreach ($entry in $op.responses.GetEnumerator()) {
        $response = $entry.Value
        if ($response.'$ref') { $response = Resolve-LocalRef $response.'$ref' }
        foreach ($media in $response.content.Values) {
            Require ($media.examples.Count -gt 0) "No examples: $($op.operationId) $($entry.Key)"
            foreach ($case in $media.examples.GetEnumerator()) {
                Require (Matches-Schema $media.schema $case.Value.value) "Invalid example: $($op.operationId) $($case.Key)"
                if ([int]$entry.Key -ge 400) {
                    Require ($case.Value.value.status -eq [int]$entry.Key) "Problem status mismatch: $($case.Key)"
                }
                $count++
            }
        }
    }
}

$caseParams = @($caseRoute.parameters | Where-Object in -CEQ 'query')
$mandatory = @($caseParams | Where-Object required | ForEach-Object name)
$optional = @($caseParams | Where-Object { -not $_.required } | ForEach-Object name)
Require (($mandatory -join ',') -ceq 'projectionVersion,rowKey' -and
    ($optional -join ',') -ceq 'sourceDocumentId,sourceProjectionVersion,sourceRowKey') 'Exact proof-case query operands drifted.'
foreach ($item in $caseParams) {
    Require (Matches-Schema $item.schema $item.example) "Invalid exact selector example: $($item.name)"
}
Require (-not (Matches-Schema $spec.components.schemas.ProofCaseRowKey ' guessed-row ')) 'Proof case must reject padded row selectors.'
$caseMedia = $caseRoute.post.requestBody.content['application/json']
Require ($caseRoute.post.requestBody.required) 'Scoped proof actions must require an intent body.'
foreach ($caseExample in $caseMedia.examples.GetEnumerator()) {
    Require (Matches-Schema $caseMedia.schema $caseExample.Value.value) "Invalid proof action example: $($caseExample.Key)"
}
$wrong = $caseMedia.examples.link.value.Clone()
$wrong.actorId = $caseMedia.examples.renew.value.linkId
Require (-not (Matches-Schema $caseMedia.schema $wrong)) 'Proof action allowed a caller-supplied actor.'
$wrong = $caseMedia.examples.renew.value.Clone()
$wrong.linkId = $null
Require (-not (Matches-Schema $caseMedia.schema $wrong)) 'Renewal must name its exact prior authorization.'
$wrong = $caseMedia.examples.relyOnSource.value.Clone()
$wrong.Remove('assertionId')
Require (-not (Matches-Schema $caseMedia.schema $wrong)) 'Reliance cannot omit the selected link assertion.'
$wrong = $caseMedia.examples.unresolved.value.Clone()
$wrong.linkId = $caseMedia.examples.renew.value.linkId
Require (-not (Matches-Schema $caseMedia.schema $wrong)) 'An unresolved action cannot also select a link.'
$wrong = $caseMedia.examples.establish.value.Clone()
$wrong.assertions = @(@{assertionId=('a' * 64);version=0})
Require (-not (Matches-Schema $caseMedia.schema $wrong)) 'An unreviewed assertion is not an approved pin.'
$wrong = $caseRoute.get.responses['200'].content['application/json'].examples.disabledPending.value.Clone()
$wrong.availableActions = @('establish')
Require (-not (Matches-Schema $spec.components.schemas.ProofCaseView $wrong)) 'Disabled installations must not advertise case actions.'

$continueInput = $continuation.post.requestBody.content['application/json']
$continueOutput = $continuation.get.responses['200'].content['application/json']
Require ($continuation.post.requestBody.required) 'Continuation must require a save/clear envelope.'
foreach ($side in @($continuation.get, $continuation.post)) {
    $header = Resolve-LocalRef $side.responses['200'].headers['Cache-Control'].'$ref'
    Require ($header.required -and $header.schema.const -ceq 'no-store') 'Continuation response must be private and noncacheable.'
}
foreach ($case in $continueInput.examples.GetEnumerator()) {
    Require (Matches-Schema $continueInput.schema $case.Value.value) "Invalid continuation request example: $($case.Key)"
}
$write = $continueInput.examples.saveException.value.Clone()
$write.target = $write.target.Clone()
$write.target.issueCode = $null
Require (-not (Matches-Schema $continueInput.schema $write)) 'An exception requires a non-null allowed issue for the exact row.'
$write.target.issueCode = 'missing_fields'
$write.target.rowKey = "Nomenclature/4`n"
Require (-not (Matches-Schema $continueInput.schema $write)) 'A row key cannot contain a trailing newline.'
$write.Remove('target')
Require (-not (Matches-Schema $continueInput.schema $write)) 'Omitting target must not clear continuation.'
$write.target = $null
$write.accountId = $continueInput.examples.saveException.value.target.documentId
Require (-not (Matches-Schema $continueInput.schema $write)) 'Caller-supplied account selection is not accepted.'
$ready = $continueOutput.examples.readyRow.value.Clone()
$ready.target = $ready.target.Clone()
$ready.target.issueCode = $null
Require (-not (Matches-Schema $continueOutput.schema $ready)) 'A returned row must omit issueCode, even if input may send null.'
$ready.target = $continueOutput.examples.readyRow.value.target
$ready.state = 'unavailable'
Require (-not (Matches-Schema $continueOutput.schema $ready)) 'Unavailable continuation must not expose stale coordinates.'
$ready.target = $null
$ready.state = 'read_only'
Require (-not (Matches-Schema $continueOutput.schema $ready)) 'Read-only continuation must not expose the private head version.'

$reviewBody = $reviewSave.requestBody.content['application/json']
$inventory = @{items=@();nextOffset=$null;nextCursor=$null}
Require (Matches-Schema $spec.components.schemas.DocumentInventoryPage $inventory) 'Empty receipt inventory is invalid.'
$inventory['transcript'] = 'not part of a summary'
Require (-not (Matches-Schema $spec.components.schemas.DocumentInventoryPage $inventory)) 'Inventory allows private extra fields.'
$manual = @{operationId='11111111-1111-4111-8111-111111111111';reason='Synthetic reference';
    identity=@{productId='P-9';lineId='L-2';partId='P-7'};values=@(@{field='suggestedHs';value='7318.15'})}
Require (Matches-Schema $spec.components.schemas.ProductLineInput $manual) 'Invalid manual baseline example.'
$manual.actorId = $account.id
Require (-not (Matches-Schema $spec.components.schemas.ProductLineInput $manual)) 'Baseline accepts an actor supplied by the client.'
$blanketSource = @{documentId='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'; assertions=@(@{assertionId=('a' * 64);version=1})}
$blanketInput = @{operationId=$manual.operationId; reason='Synthetic matched supplier';source=$blanketSource;
    reviewedBlanketSupplier=$true}
Require (Matches-Schema $spec.components.schemas.ProductLinkInput $blanketInput) 'Reviewed blanket supplier opt-in is not accepted.'
$blanketInput.uniquePartHsOnly = $true
Require (-not (Matches-Schema $spec.components.schemas.ProductLinkInput $blanketInput)) 'Blanket supplier and classification-only modes cannot both be enabled.'
$blanketLink = @{id='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';operationId=$manual.operationId;reason=$blanketInput.reason;
    actorId=$account.id;createdAt='2030-01-01T00:00:00Z';source=$blanketSource;active=$false;reviewedBlanketSupplier=$true}
Require (Matches-Schema $spec.components.schemas.ProductLink $blanketLink) 'Association must retain the blanket supplier opt-in independently of current activity.'
$blanketLink.reviewedBlanketSupplier = 'true'
Require (-not (Matches-Schema $spec.components.schemas.ProductLink $blanketLink)) 'Blanket supplier output marker must not be coerced from text.'
$ctx = @{page=1;fragmentOrdinal=1;headerLine=2;rowLine=3}
Require (Matches-Schema $spec.components.schemas.CandidateAssertion.properties.rowContext $ctx) 'Invalid table coordinate.'
$ctx.rowLine = 0
Require (-not (Matches-Schema $spec.components.schemas.CandidateAssertion.properties.rowContext $ctx)) 'Zero-based table citation allowed.'
foreach ($example in $reviewBody.examples.Values) {
    Require (Matches-Schema $reviewBody.schema $example.value) 'Invalid decision request example.'
}
$unsafeReview = $reviewBody.examples.accept.value.Clone()
$unsafeReview.actorId = $account.id
Require (-not (Matches-Schema $reviewBody.schema $unsafeReview)) 'Review mutation trusts a client-supplied actor.'
$unsafeReview = $reviewBody.examples.correct.value.Clone()
$unsafeReview.Remove('reason')
Require (-not (Matches-Schema $reviewBody.schema $unsafeReview)) 'Correction without a reason was allowed.'
$unsafeReview = $reviewBody.examples.reject.value.Clone()
$unsafeReview.correctedValue = '12.75'
Require (-not (Matches-Schema $reviewBody.schema $unsafeReview)) 'Rejected assertion leaked a corrected value.'
$invalidDetail = $reviewDetail.responses['200'].content['application/json'].examples.unreviewed.value.Clone()
$invalidDetail.latestDecision = $reviewDetail.responses['200'].content['application/json'].examples.corrected.value.latestDecision
Require (-not (Matches-Schema $spec.components.schemas.ReviewDetail $invalidDetail)) 'Unreviewed assertion cannot already have a decision.'
$statusExamples = $status.responses['200'].content['application/json'].examples
$resultExamples = $result.responses['200'].content['application/json'].examples
$candidateExamples = $candidates.responses['200'].content['application/json'].examples
$unsafeCandidate = $candidateExamples.native.value.assertions[0].Clone()
$unsafeCandidate.unit = $null
Require (-not (Matches-Schema $spec.components.schemas.CandidateAssertion $unsafeCandidate)) 'Measured candidate accepted without its unit.'
$unsafeCandidate = $candidateExamples.printed.value.assertions[1].Clone()
$unsafeCandidate.normalizedValue = 'CA'
Require (-not (Matches-Schema $spec.components.schemas.CandidateAssertion $unsafeCandidate)) 'Unresolved origin accepted with a normalized value.'
$unsafeEvidence = $candidateExamples.native.value.assertions[0].evidence[0].Clone()
$unsafeEvidence.Remove('cellSource')
Require (-not (Matches-Schema $spec.components.schemas.CandidateEvidence $unsafeEvidence)) 'Native evidence accepted without its storage provenance.'
foreach ($state in 'Queued','Processing','Completed','Failed') {
    Require ($statusExamples.Values.value.state -ccontains $state) "Missing state: $state"
}
foreach ($case in 'materialsRow','nativeWorkbook','unconfirmedLink','originNotDemonstrated','unreadableSection','csvCell') {
    Require ($resultExamples.Contains($case)) "Missing mock case: $case"
}
Require ($resultExamples.unreadableSection.value.warnings[0].locator.page -eq 1) 'Missing original page warning.'
Require ($resultExamples.materialsRow.value.documentId -ne $resultExamples.unreadableSection.value.documentId) 'Two uploads must have distinct IDs.'
Require ($resultExamples.unreadableSection.value.documentId -eq $statusExamples.completed.value.id) 'Mock status/result ID mismatch.'

$badStatus = $statusExamples.failed.value.Clone()
$badStatus.Remove('failureCode')
Require (-not (Matches-Schema $spec.components.schemas.DocumentStatus $badStatus)) 'Failed must include a cause.'
Require (-not (Matches-Schema $spec.components.schemas.Locator @{kind='page';page=0})) 'Page numbers start at one.'
Require (-not (Matches-Schema $spec.components.schemas.Locator @{kind='cells';sheet='Materials'})) 'Missing cell range accepted.'
$empty = $resultExamples.unreadableSection.value.Clone()
$empty.fragments = @()
Require (Matches-Schema $spec.components.schemas.ReadResult $empty) 'A partial reading may contain only a warning.'
$empty.warnings = @()
Require (-not (Matches-Schema $spec.components.schemas.ReadResult $empty)) 'An empty reading must explain why.'
$badWorkbook = $resultExamples.nativeWorkbook.value.Clone()
$badWorkbook.Remove('workbook')
Require (-not (Matches-Schema $spec.components.schemas.ReadResult $badWorkbook)) 'A native workbook needs sheet metadata.'
$badWorkbook = $resultExamples.nativeWorkbook.value.Clone()
$badWorkbook.fragments = @(@{ method='native'; text='0'; cell=@{ kind='number'; source='literal' }; locator=@{ kind='page'; page=1 } })
Require (-not (Matches-Schema $spec.components.schemas.ReadResult $badWorkbook)) 'A native workbook cannot attribute its cell value to a printed page.'
$searchBody = $search.requestBody.content['application/json']
Require (Matches-Schema $searchBody.schema $searchBody.examples.scoped.value) 'Invalid search request example.'
Require (-not (Matches-Schema $searchBody.schema @{query='demo';topK=51})) 'Unbounded result limit accepted.'
$indexExample = $index.responses['200'].content['application/json'].examples.failed.value.Clone()
$indexExample.Remove('failureCode')
Require (-not (Matches-Schema $spec.components.schemas.DocumentIndexStatus $indexExample)) 'Failed indexing must include a cause.'
$hit = $search.responses['200'].content['application/json'].examples.hit.value.results[0].Clone()
$hit.pageLocator = @{kind='page';page=21}
Require (-not (Matches-Schema $spec.components.schemas.SemanticSearchHit $hit)) 'Out-of-bounds search page accepted.'
$word = @{text='Example'; x=0; y=12; width=30; height=11}
$fragment = @{method='ocr';locator=@{kind='page';page=1};text='Example';words=@($word)}
Require (Matches-Schema $spec.components.schemas.Fragment $fragment) 'Valid local OCR geometry rejected.'
$word.width = 0
Require (-not (Matches-Schema $spec.components.schemas.Fragment $fragment)) 'Zero-width OCR word accepted.'
$word.width = 30
$fragment.method = 'native'
Require (-not (Matches-Schema $spec.components.schemas.Fragment $fragment)) 'Native cell unexpectedly permitted page OCR geometry.'
$start = @{field='validFrom';rawValue='2030-02-05';normalizedValue='2030-02-05';unit=$null;status='candidate';
    evidence=@(@{locator=@{kind='page';page=1};excerpt='Validity start: 2030-02-05'})}
Require (Matches-Schema $spec.components.schemas.CandidateAssertion $start) 'A cited validity start must be reviewable.'
$proof = @{field='validFrom';value='2030-02-05';version=1;assertionId=('a' * 64);source=$start}
$certificate = @{eligibleForReliance=$false;restriction='origin_validity_unconfirmed';reviewedProofs=@($proof)}
Require (Matches-Schema $spec.components.schemas.ProductCertificateQualification $certificate) 'A partial certificate must allow a reviewed endpoint with its source.'
$proof.Remove('source')
Require (-not (Matches-Schema $spec.components.schemas.ProductCertificateQualification $certificate)) 'Certificate proof without a citation was accepted by the schema.'
Write-Output "PASS: $count response examples, document/search/review and tracker operations, workspace access contract, demo fixtures and schema guardrails."
