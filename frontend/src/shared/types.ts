export type UserProfile = {
  id: string
  firstName: string
  lastName: string
  email: string
  isEmailVerified: boolean
  createdAt: string
}

export type AuthResult = {
  accessToken: string
  expiresAt: string
  user: UserProfile
}

export type WorkspaceSummary = {
  id: string
  name: string
  slug: string
  description: string | null
  userRole: string
  createdAt: string
  updatedAt: string
}

export type WorkspaceDetail = WorkspaceSummary & {
  ownerId: string
  members: {
    userId: string
    firstName: string
    lastName: string
    email: string
    role: string
    joinedAt: string
  }[]
}

export type WorkspaceInvitation = {
  id: string
  workspaceId: string
  email: string
  role: string
  status: string
  expiresAt: string
  createdAt: string
}

export type WorkspaceNotification = {
  workspaceId: string
  eventType: string
  resourceId: string
  status: string
  occurredAtUtc: string
}

export type IntegrationConnection = {
  id: string
  workspaceId: string
  userId: string
  provider: string
  displayName: string
  externalAccountId: string
  status: string
  healthMessage: string | null
  createdAt: string
  updatedAt: string
  lastHealthCheckedAt: string | null
  scopes: string | null
  accessTokenExpiresAtUtc: string | null
  refreshTokenExpiresAtUtc: string | null
}

export type IntegrationProviderCatalog = {
  provider: string
  displayName: string
  isConfigured: boolean
  requestedScopes: string
}

export type McpServer = {
  id: string
  workspaceId: string
  name: string
  baseUrl: string
  transportType: string
  authType: string
  isEnabled: boolean
  status: string
  createdAt: string
  updatedAt: string
  lastHeartbeatAt: string | null
  lastError: string | null
}

export type McpClient = {
  id: string
  workspaceId: string
  name: string
  clientId: string
  displayName: string | null
  allowedScopes: string
  status: string
  createdAt: string
  updatedAt: string
}

export type McpTool = {
  id: string
  workspaceId: string
  serverId: string
  provider: string
  toolName: string
  description: string
  inputSchema: string
  outputSchema: string
  requiredPermissions: string
  riskLevel: string
  enabled: boolean
  discoveredAt: string
  version: string
  handlerReference: string
}

export type McpClientRegistration = {
  id: string
  workspaceId: string
  name: string
  clientId: string
  secret: string
  displayName: string | null
  allowedScopes: string
  status: string
  createdAt: string
  updatedAt: string
}

export type McpClientCredential = {
  clientId: string
  secret: string
  createdAt: string
  expiresAt: string
}

export type McpToolInvocation = {
  toolName: string
  result: string
  riskLevel: string
  success: boolean
  invokedAt: string
}

export type McpInvocationHistory = {
  id: string
  workspaceId: string
  clientId: string
  toolName: string
  riskLevel: string
  succeeded: boolean
  resultSummary: string | null
  errorMessage: string | null
  startedAtUtc: string
  completedAtUtc: string
  durationMilliseconds: number
}

export type McpDiscoveryRun = {
  id: string
  workspaceId: string
  serverId: string
  succeeded: boolean
  discoveredToolCount: number
  errorMessage: string | null
  startedAtUtc: string
  completedAtUtc: string
}

export type KnowledgeDocument = {
  id: string
  workspaceId: string
  name: string
  category: string
  versionNumber: number
  isCurrent: boolean
  isPrivate: boolean
  contentType: string
  sizeBytes: number
  status: string
  processingError: string | null
  createdAt: string
  indexedAt: string | null
}

export type KnowledgeSearchHit = {
  documentId: string
  documentName: string
  chunkOrdinal: number
  excerpt: string
  sourceType: string
  sourceId: string
  sourceUri: string | null
}

export type KnowledgeCitation = {
  citationId: string
  documentId: string
  sourceType: string
  sourceId: string
  documentName: string
  chunkOrdinal: number
  excerpt: string
  sourceUri: string | null
}

export type KnowledgeAnswer = {
  traceId: string
  answer: string
  citations: KnowledgeCitation[]
  isGrounded: boolean
}

export type KnowledgeRetrievalTrace = {
  id: string
  createdAtUtc: string
  isGrounded: boolean
  resultCode: string
  citations: {
    citationId: string
    documentId: string
    sourceType: string
    sourceId: string
    chunkOrdinal: number
  }[]
}

export type KnowledgeRagEvaluation = {
  id: string
  createdAtUtc: string
  caseCount: number
  contextPrecisionAtK: number
  contextRecallAtK: number
  meanReciprocalRank: number
  citationPrecision: number
  citationRecall: number
  groundedAnswerRate: number
  cases: KnowledgeRagEvaluationCase[]
}

export type KnowledgeRagEvaluationCase = {
  query: string
  relevantDocumentIds: string[]
  retrievedDocumentIds: string[]
  contextPrecisionAtK: number
  contextRecallAtK: number
  reciprocalRank: number
  citationPrecision: number
  citationRecall: number
  groundedAnswer: boolean
}

export type KnowledgeSource = {
  id: string
  workspaceId: string
  provider: string
  providerSourceId: string
  name: string
  sourceUri: string | null
  status: string
  isActive: boolean
  lastSyncedAtUtc: string | null
  lastError: string | null
  createdAt: string
  updatedAt: string
}

export type AgentProfile = {
  id: string
  workspaceId: string
  name: string
  description: string
  instructions: string
  modelProvider: string
  modelName: string
  allowedToolNames: string[]
  allowedKnowledgeSourceIds: string[] | null
  temperature: number
  maximumTokens: number
  maximumToolCalls: number
  maximumIterations: number
  executionTimeoutSeconds: number
  isEnabled: boolean
  createdAtUtc: string
  updatedAtUtc: string
}

export type SaveAgentProfileRequest = Omit<
  AgentProfile,
  'id' | 'workspaceId' | 'createdAtUtc' | 'updatedAtUtc'
>

export type AgentToolOption = {
  toolName: string
  description: string
  inputSchema: string
  riskLevel: string
  enabled: boolean
}

export type AgentConversationSummary = {
  id: string
  workspaceId: string
  agentProfileId: string
  agentProfileName: string
  title: string
  activeExecutionId: string | null
  createdAtUtc: string
  updatedAtUtc: string
}

export type AgentConversationMessage = {
  id: string
  executionId: string | null
  role: string
  content: string
  createdAtUtc: string
}

export type AgentExecutionStep = {
  id: string
  sequence: number
  operationType: string
  description: string
  toolName: string | null
  status: string
  resultSummary: string | null
  errorCode: string | null
  createdAtUtc: string
  completedAtUtc: string | null
}

export type AgentExecution = {
  id: string
  conversationId: string
  taskDescription: string
  status: string
  planSummaryJson: string
  result: string | null
  errorCode: string | null
  createdAtUtc: string
  startedAtUtc: string
  completedAtUtc: string | null
  canResume: boolean
  recoveryAttempts: number
  recoveryAvailableAtUtc: string | null
  steps: AgentExecutionStep[]
}

export type AgentConversationDetail = {
  conversation: AgentConversationSummary
  messages: AgentConversationMessage[]
  executions: AgentExecution[]
}

export type AgentExecutionStatusUpdate = {
  userId: string
  workspaceId: string
  conversationId: string
  executionId: string
  status: string
  updatedAtUtc: string
}

export type AgentExecutionResponseChunk = {
  userId: string
  workspaceId: string
  conversationId: string
  executionId: string
  content: string
}

export type ApprovalPolicy = {
  id: string
  workspaceId: string
  name: string
  provider: string
  operation: string
  minimumRiskLevel: string
  version: number
  isEnabled: boolean
  createdAtUtc: string
  updatedAtUtc: string
}

export type SaveApprovalPolicyRequest = {
  name: string
  provider: string
  operation: string
  minimumRiskLevel: string
  isEnabled: boolean
}

export type ApprovalRequest = {
  id: string
  workspaceId: string
  policyId: string
  policyVersion: number
  requestedByUserId: string
  agentProfileId: string | null
  executionId: string | null
  executionStepId: string | null
  provider: string
  operation: string
  toolIdentifier: string
  targetResource: string
  riskLevel: string
  argumentsRedacted: string
  expectedEffect: string
  reason: string
  operationHash: string
  status: string
  createdAtUtc: string
  expiresAtUtc: string
  decisions: ApprovalDecision[]
}

export type ApprovalDecision = {
  id: string
  decidedByUserId: string
  decision: string
  comment: string | null
  operationHashVerified: string
  decidedAtUtc: string
}

export type CreateApprovalRequest = {
  provider: string
  operation: string
  toolIdentifier: string
  targetResource: string
  riskLevel: string
  argumentsJson: string
  expectedEffect: string
  reason: string
}

export type AuditEvent = {
  id: string
  workspaceId: string
  actorUserId: string | null
  mcpClientId: string | null
  agentProfileId: string | null
  executionId: string | null
  conversationId: string | null
  eventType: string
  action: string
  targetType: string
  targetResource: string | null
  provider: string | null
  operation: string | null
  toolIdentifier: string | null
  redactedArgumentsJson: string
  retrievedSourceReferencesJson: string
  policyDecision: string | null
  approvalRequestId: string | null
  policyVersion: number | null
  outcome: string
  failureClassification: string | null
  redactedDetailsJson: string
  correlationId: string
  occurredAtUtc: string
}

export type AuditEventPage = {
  items: AuditEvent[]
  totalCount: number
  page: number
  pageSize: number
}
