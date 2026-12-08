// Role names must match the backend JWT "role" claim (check OpenAPI v0.2.3).
export const ROLES = {
  STUDENT: 'Student',
  INSTRUCTOR: 'Instructor',
  RESEARCH_ASSISTANT: 'ResearchAssistant',
  LAB_MANAGER: 'LabManager',
  SECRETARY: 'Secretary',
  ADMIN: 'Admin',
};
export const STAFF = [ROLES.INSTRUCTOR, ROLES.RESEARCH_ASSISTANT];
