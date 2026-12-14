// Role names match the Role enum in OpenAPI v0.2.3 (returned by /users/me).
export const ROLES = {
  STUDENT: 'STUDENT',
  INSTRUCTOR: 'INSTRUCTOR',
  RESEARCH_ASSISTANT: 'RESEARCH_ASSISTANT',
  SECRETARY: 'SECRETARY',
  ADMIN: 'ADMIN',
};
export const STAFF = [ROLES.INSTRUCTOR, ROLES.RESEARCH_ASSISTANT];
