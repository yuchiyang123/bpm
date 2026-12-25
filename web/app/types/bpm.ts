export type ConditionLeaf = { field: string; op: string; value: string };
export type ConditionGroup = { operator: string; leaves?: ConditionLeaf[] | null; groups?: ConditionGroup[] | null };

export type FlowRule = { sort: number; condition?: ConditionGroup | null; action?: { type: number; targetUser: number; message?: string | null } | null };
export type FlowNode = { id: string; stageName: string; type: number; positionX: number; positionY: number; rules?: FlowRule[] | null };
export type FlowEdge = { sourceNodeId: string; targetNodeId: string; condition?: ConditionGroup | null };
export type FlowSnapshot = { versionId: number; flowId: number; flowName?: string; flowVersion?: string; nodes: FlowNode[]; edges: FlowEdge[] };

export type InputType =
  | "text" | "textarea" | "number" | "currency" | "date" | "time" | "daterange" | "select" | "multiselect"
  | "radio" | "checkbox" | "checkboxgroup" | "switch" | "file" | "table";
export type ComponentType = InputType | "button" | "heading" | "paragraph" | "divider" | "section" | "columns";

export type FormOption = { value: string; label: string };
export type FormRules = {
  minLength?: number; maxLength?: number; min?: number; max?: number; minDate?: string; maxDate?: string;
  minItems?: number; maxItems?: number; format?: string; pattern?: string; patternMessage?: string;
};
export type FormProps = {
  rows?: number; decimals?: number; unit?: string; trueValue?: string; falseValue?: string; sumFrom?: string;
  accept?: string[]; maxFiles?: number; maxSizeMb?: number;
  action?: "submit" | "draft" | "reset" | "custom"; variant?: "solid" | "outline"; setField?: string; setValue?: string; thenSubmit?: boolean;
  level?: number; text?: string;
};
export type ColumnType = "text" | "number" | "currency" | "date" | "select" | "checkbox";
export type TableColumn = { key: string; label: string; type: ColumnType; required?: boolean; sum?: boolean; options?: FormOption[] };

export type FormComponent = {
  id: string; type: ComponentType; key: string; label: string; help?: string; placeholder?: string;
  default?: unknown; required?: boolean; width: number; rules?: FormRules; options?: FormOption[];
  visibleWhen?: ConditionGroup | null; stages?: string[]; props?: FormProps; slots?: FormComponent[][]; columns?: TableColumn[];
};
export type FormSchema = { titleKey?: string | null; components: FormComponent[] };
export type FormValues = Record<string, unknown>;
export type FileValue = { id: string; name: string; size: number };

export type StageMode = "auto" | "manual" | "assigned";
export type FlowBinding = { fieldMap: Record<string, string>; stages: Record<string, { mode: StageMode; roleId?: string | null }> };
export type FlowField = { name: string; numeric: boolean; values: string[]; usedAt: string[]; suggested: string; suggestedOptions: string[]; suggestedStages: string[] };
export type FlowStage = { id: string; name: string; type: number; suggestedMode: StageMode; fields: string[]; messages: string[] };
export type FlowAnalysis = { fields: FlowField[]; stages: FlowStage[] };

export type FormSummary = {
  id: number; name: string; description: string; flowName?: string; publishedNumber?: number; hasUnpublished: boolean;
  archived: boolean; updatedAt: string; updatedBy: string; caseCount: number;
};
export type FormDetail = {
  id: number; name: string; description: string; schema: FormSchema; binding: FlowBinding; flow?: FlowSnapshot; analysis?: FlowAnalysis;
  revision: number; publishedNumber?: number; hasUnpublished: boolean; archived: boolean;
};
export type Issue = { level: "error" | "warning"; code: string; message: string; target: "form" | "fields" | "stages"; ref?: string };
export type FlowListItem = { id: number; flowName: string; description?: string; flowVersionList: { versionId: number; flowVersion: string; isActive: boolean }[] };
export type FlowList = { items: FlowListItem[]; fetchedAt: string; stale: boolean };

export type NodeState = "joining" | "waiting" | "done" | "stuck";
export type SimStep = { nodeId: string; name: string; order: number; state: NodeState; roleName?: string; reason?: string; rules: { message?: string; actionType?: number }[] };
export type Simulation = { steps: SimStep[]; edges: number[]; status: "running" | "completed" | "stuck"; stuckReason?: string };

export type ApplyItem = { id: number; name: string; description: string; number: number; publishedAt: string; flowName?: string };
export type ApplyForm = { formId: number; versionId: number; number: number; name: string; description: string; schema: FormSchema };

export type CaseStatus = "draft" | "running" | "completed" | "stuck" | "withdrawn";
export type CaseSummary = {
  id: number; no: string; title: string; formName: string; applicantName: string; status: CaseStatus; outcome?: string;
  currentStages: string[]; updatedAt: string; submittedAt?: string;
};
export type CasePage = { items: CaseSummary[]; total: number; page: number; pageSize: number; counts: Partial<Record<CaseStatus, number>> };
export type Todo = { caseId: number; no: string; title: string; formName: string; applicantName: string; nodeId: string; stageName: string; roleName: string; since: string };
export type CaseNode = {
  nodeId: string; name: string; state: NodeState; roleId?: string; roleName?: string; reason?: string; arrivedAt: string;
  completedAt?: string; completedBy?: string; canHandle: boolean; canReopen: boolean;
};
export type CaseEvent = {
  id: number; at: string; type: "submitted" | "waiting" | "completed" | "autoPassed" | "joining" | "notice" | "stuck" | "finished" | "withdrawn" | "reopened";
  nodeId?: string; nodeName?: string; actorName?: string; roleName?: string; message?: string; actionType?: number; data?: FormValues;
};
export type CaseDetail = {
  id: number; no: string; title: string; formId: number; formName: string; formNumber: number; applicantName: string; isMine: boolean;
  status: CaseStatus; outcome?: string; createdAt: string; submittedAt?: string; finishedAt?: string; data: FormValues; schema: FormSchema;
  flow: FlowSnapshot; stageRoles: Record<string, string>; nodes: CaseNode[]; takenEdges: number[]; events: CaseEvent[]; canWithdraw: boolean;
};

export type Me = { isAuthenticated: boolean; id: string; name: string; roles: string[]; isDesigner: boolean; devSwitch: boolean };
export type DevUser = { id: string; name: string; title: string; roles: string[] };
export type Role = { id: string; name: string };
