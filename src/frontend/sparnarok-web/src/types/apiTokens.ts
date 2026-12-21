/**
 * DTOs de Frontend para la gestión de Personal Access Tokens (PAT) y scopes MCP (ADR-0022).
 */

export interface CreateApiTokenRequestDto {
  name: string;
  scopes: string[];
  expiresInDays?: number | null;
}

export interface ApiTokenSummaryDto {
  id: string;
  name: string;
  tokenPrefix: string;
  scopes: string[];
  createdAtUtc: string;
  expiresAtUtc?: string | null;
  lastUsedAtUtc?: string | null;
  revokedAtUtc?: string | null;
  isActive: boolean;
}

export interface CreateApiTokenResponseDto {
  token: ApiTokenSummaryDto;
  plainTextToken: string;
}

export interface McpScopeCatalogItemDto {
  scope: string;
  requiresAdmin: boolean;
  eligible: boolean;
}
