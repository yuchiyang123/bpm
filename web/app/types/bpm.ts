export type ConditionLeaf = { field: string; op: string; value: string };
export type ConditionGroup = { operator: string; leaves?: ConditionLeaf[] | null; groups?: ConditionGroup[] | null };

/** 通知寄給誰；沒有就是申請人。 */
export type Recipient = { roleId?: string | null; personId?: string | null; personName?: string | null; fieldKey?: string | null };
export type FlowRule = { sort: number; condition?: ConditionGroup | null; action?: { type: number; targetUser: number; message?: string | null; to?: Recipient | null } | null };
export type FlowNode = { id: string; stageName: string; type: number; positionX: number; positionY: number; rules?: FlowRule[] | null };
export type FlowEdge = { sourceNodeId: string; targetNodeId: string; condition?: ConditionGroup | null };
export type FlowSnapshot = { versionId: number; flowId: number; flowName?: string; flowVersion?: string; nodes: FlowNode[]; edges: FlowEdge[]; revision?: number | null };
export type FlowDraft = { name: string; nodes: FlowNode[]; edges: FlowEdge[] };
export type OwnFlow = { versionId: number; name: string; flowVersion: string; updatedAt: string; updatedBy: string; usedBy: string[] };
/** 條件可以選的欄位；choices 是 null 代表自己填值。 */
export type ConditionField = { key: string; label: string; choices: string[] | null };

export type InputType =
  | "text" | "textarea" | "number" | "currency" | "date" | "time" | "daterange" | "select" | "multiselect"
  | "radio" | "checkbox" | "checkboxgroup" | "switch" | "file" | "table"
  | "period" | "employee" | "leavetype" | "leaverecord";
export type ComponentType = InputType | "button" | "heading" | "paragraph" | "divider" | "section" | "columns";

export type FormOption = { value: string; label: string };
export type FormRules = {
  minLength?: number; maxLength?: number; min?: number; max?: number; minDate?: string; maxDate?: string;
  minItems?: number; maxItems?: number; format?: string; pattern?: string; patternMessage?: string;
};
export type CalcKind = "duration" | "formula" | "lookup" | "balance" | "when";
export type CalcCase = { when?: ConditionGroup | null; value: string };
/** 由系統算出值的方式，欄位意義見後端 FormCalc。 */
export type FormCalc = {
  kind: CalcKind; from?: string; measure?: "workdays" | "workhours" | "days"; typeKey?: string; expr?: string; of?: string; field?: string; cases?: CalcCase[]; else?: string;
};
export type FormProps = {
  calc?: FormCalc; busyDuring?: string;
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
  visibleWhen?: ConditionGroup | null; stages?: string[]; readers?: { applicant: boolean; stages: string[]; roles: string[] }; props?: FormProps; slots?: FormComponent[][]; columns?: TableColumn[];
};
/** 一群人；全部空的就是沒有人。 */
export type Audience = { roles: string[]; departments: string[]; people: { id: string; name: string }[] };
/** apply 是空的代表所有人都能申請；watch 是空的代表沒有另外開放。 */
export type FormAccess = { apply?: Audience | null; watch?: Audience | null; watchDepartment?: Audience | null; watchTeam?: boolean; handlersOnlyWhileWaiting?: boolean };
export type FormSchema = { titleKey?: string | null; components: FormComponent[] };
export type FormValues = Record<string, unknown>;
export type FileValue = { id: string; name: string; size: number };

export type StageMode = "auto" | "manual" | "assigned";
export type LeaveSetting = { action: "request" | "cancel"; typeKey?: string | null; periodKey?: string | null; proofKey?: string | null; recordKey?: string | null; approvedNodeId?: string | null };
/** 「@person」配 personId，「@field」配 fieldKey。 */
export type StageSetting = { mode: StageMode; roleId?: string | null; personId?: string | null; personName?: string | null; fieldKey?: string | null };
export type FlowBinding = { leave?: LeaveSetting | null; fieldMap: Record<string, string>; stages: Record<string, StageSetting> };
export type FlowField = { name: string; numeric: boolean; values: string[]; usedAt: string[]; suggested: string; suggestedOptions: string[]; suggestedStages: string[] };
export type FlowStage = { id: string; name: string; type: number; suggestedMode: StageMode; fields: string[]; messages: string[] };
export type FlowAnalysis = { fields: FlowField[]; stages: FlowStage[] };

export type FormSummary = {
  id: number; name: string; description: string; category: string; flowName?: string; publishedNumber?: number; hasUnpublished: boolean;
  archived: boolean; updatedAt: string; updatedBy: string; caseCount: number;
};
export type FormDetail = {
  id: number; name: string; description: string; category: string; access: FormAccess; schema: FormSchema; binding: FlowBinding; flow?: FlowSnapshot; analysis?: FlowAnalysis;
  revision: number; publishedNumber?: number; hasUnpublished: boolean; archived: boolean;
};
export type Issue = { level: "error" | "warning"; code: string; message: string; target: "form" | "fields" | "stages"; ref?: string };
export type FlowListItem = { id: number; flowName: string; description?: string; flowVersionList: { versionId: number; flowVersion: string; isActive: boolean }[] };
export type FlowList = { items: FlowListItem[]; fetchedAt?: string | null; stale: boolean };

export type NodeState = "joining" | "waiting" | "done" | "stuck";
export type SimStep = { nodeId: string; name: string; order: number; state: NodeState; roleName?: string; reason?: string; rules: { message?: string; actionType?: number }[] };
export type Simulation = { steps: SimStep[]; edges: number[]; status: "running" | "completed" | "stuck"; stuckReason?: string };

export type ApplyItem = { id: number; name: string; description: string; category: string; number: number; publishedAt: string; flowName?: string };
export type ApplyForm = { formId: number; versionId: number; number: number; name: string; description: string; schema: FormSchema };

export type CaseStatus = "draft" | "running" | "completed" | "stuck" | "withdrawn" | "returned";
export type CaseSummary = {
  id: number; no: string; title: string; formName: string; applicantName: string; status: CaseStatus; outcome?: string;
  currentStages: string[]; updatedAt: string; submittedAt?: string;
};
export type CaseForm = { id: number; name: string; category: string; categoryName: string; count: number };
export type CasePage = { forms: CaseForm[]; items: CaseSummary[]; total: number; page: number; pageSize: number; counts: Partial<Record<CaseStatus, number>> };
export type Todo = { caseId: number; no: string; title: string; formName: string; applicantName: string; nodeId: string; stageName: string; roleName: string; since: string; kind: "handle" | "sign" | "revise" };
export type CaseSigner = { id: number; userId: string; name: string; state: "asked" | "agreed" | "objected"; reason: string; comment: string; askedBy?: string; answeredAt?: string; canAnswer: boolean; askFiles: FileValue[]; files: FileValue[] };
/** 案件歷程裡的人，用登入帳號對。id 是員工編號。 */
export type CasePerson = { id: string; department: string; title: string; photoId?: string | null };
export type PersonCard = CasePerson & { name: string; email: string; extension: string; active: boolean; online: boolean; loginAt?: string | null };
/** 送出前推算的路線。until 是推算到哪一關為止，沒有代表走得到結束。 */
export type RoutePlan = { flow: FlowSnapshot; nodes: string[]; edges: number[]; handlers: Record<string, RouteHandler>; until?: string | null; next: string[]; people: Record<string, CasePerson> };
export type RouteHandler = { label: string; role: string; people: { id: string; name: string }[] };
export type CaseNode = {
  nodeId: string; name: string; state: NodeState; roleId?: string; roleName?: string; assigneeId?: string; reason?: string; arrivedAt: string;
  completedAt?: string; completedBy?: string; canHandle: boolean; canReopen: boolean;
  canManage: boolean; canTransfer: boolean; signers: CaseSigner[]; returnTo: { nodeId: string; name: string }[];
};
export type CaseEvent = {
  id: number; at: string; type: "submitted" | "waiting" | "completed" | "autoPassed" | "joining" | "notice" | "stuck" | "finished" | "withdrawn" | "reopened"
    | "transferred" | "signerAsked" | "signerAgreed" | "signerObjected" | "signerCancelled" | "returned" | "resubmitted";
  nodeId?: string; nodeName?: string; actorName?: string; roleName?: string; message?: string; actionType?: number; data?: FormValues;
  actorId?: string; personId?: string; files: FileValue[];
};
export type CaseDetail = {
  id: number; no: string; title: string; formId: number; formName: string; formNumber: number; applicantName: string; isMine: boolean;
  status: CaseStatus; outcome?: string; createdAt: string; submittedAt?: string; finishedAt?: string; data: FormValues; schema: FormSchema;
  flow: FlowSnapshot; stageRoles: Record<string, string>; nodes: CaseNode[]; takenEdges: number[]; events: CaseEvent[]; people: Record<string, CasePerson>; canWithdraw: boolean;
  leaveParts?: DayPart[]; leaveState?: "held" | "approved" | "cancelled";
};

export type Me = { isAuthenticated: boolean; id: string; name: string; roles: string[]; isDesigner: boolean; isHr: boolean; features: string[]; devSwitch: boolean };
export type DevUser = { id: string; name: string; title: string; roles: string[] };
export type Role = { id: string; name: string };
/** 組織圖的一個部門。name 空的是沒填部門的人。 */
export type OrgUnit = { name: string; parent?: string | null; people: { id: string; name: string; title: string }[] };
export type RoleHolder = { userId: string; name: string; employeeId?: string | null; department: string; active: boolean; fixed: boolean };
export type RoleMembers = { roles: (Role & { waiting: number; people: RoleHolder[] })[]; changes: { id: number; at: string; byName: string; name: string; userId: string; role: string; added: boolean }[] };

/** 期間裡的一天：算了幾分鐘，或為什麼沒算。 */
export type DayPart = { date: string; minutes: number; full: number; kind: "work" | "makeup" | "off" | "holiday"; name: string };
export type CalcResult = { values: FormValues; notes: Record<string, string>; parts: Record<string, DayPart[]> };

export type Person = { id: string; name: string; department: string; title: string };
export type MyLeaveType = { id: string; name: string; unit: LeaveUnit; needsProof: boolean; note: string; leftDays?: number | null };
export type MyLeave = { hasEmployee: boolean; types: MyLeaveType[]; records: { id: string; name: string }[] };

export type LeaveUnit = "day" | "halfDay" | "hour" | "halfHour";
export type Shift = { id: string; name: string; start: number; end: number; breakStart?: number | null; breakEnd?: number | null; minutes?: number };
export type GrantRule = "manual" | "anniversary" | "calendar";
export type LeaveType = { id: string; name: string; unit: LeaveUnit; usesQuota: boolean; grant: GrantRule; extraDays: number; needsProof: boolean; countHolidays: boolean; enabled: boolean; sort: number; note: string };
export type CompanySetting = { weeklyOff: string; defaultShiftId: string; utcOffsetMinutes: number };
export type Company = { setting: CompanySetting; shifts: Shift[]; leaveTypes: LeaveType[]; employees: number };
export type Employee = {
  id: string; userId: string; name: string; department: string; title: string; email: string; extension: string; photoId?: string | null; managerId?: string | null; managerName?: string;
  delegateId?: string | null; delegateName?: string; delegateFrom?: string | null; delegateTo?: string | null; hireDate?: string | null; seniorityDate?: string | null; endDate?: string | null; weeklyHours?: number | null; shiftId?: string | null; active: boolean; custom: Record<string, string>;
};
export type Settlement = { name: string; lastDay: string; seniority: string; dayWage?: number | null; lines: { typeName: string; days: number; hours: number; pay?: number | null; how: string }[]; notes: string[] };
export type CalendarDay = { date: string; isWorkday: boolean; name: string };
export type RosterDay = { date: string; kind: DayPart["kind"]; name: string; shiftId?: string | null; scheduled: boolean };
export type BalanceRow = { employeeId: string; name: string; department: string; leaveTypeId: string; typeName: string; leftDays: number; usedDays: number; heldDays: number; basis?: string; expiring?: string };
export type Grants = {
  grants: { id: number; leaveTypeId: string; days: number; validFrom: string; validTo: string; note: string; createdAt: string; createdBy: string }[];
  records: { caseId: number; text: string; state: "held" | "approved" | "cancelled" }[];
};
export type ImportKind = "employees" | "calendar" | "roster" | "grants";
export type ImportMapping = {
  columns: Record<string, string> | null; custom?: string[]; values?: Record<string, Record<string, string>>; sheet?: string;
  dateOrder?: "monthFirst" | "dayFirst"; month?: string; hours?: boolean; skipBad?: boolean; blankRefs?: boolean;
};
export type ImportResult = {
  headers: string[]; headerRow: number; fields: { key: string; name: string; required: boolean; example: string }[]; mapping: ImportMapping & { columns: Record<string, string> }; remembered: boolean;
  total: number; added: number; updated: number; same: number; skipped: number; errorCount: number; errors: { row: number; column?: string; message: string; count: number }[];
  unknown: { field: string; name: string; values: { value: string; count: number; to?: string }[]; choices: { id: string; name: string }[] }[];
  notes: string[]; sheets: string[]; askMonth: boolean; askDateOrder: boolean; missingRefs: number;
  previewColumns: string[]; preview: { row: number; action: "add" | "update" | "same"; cells: string[] }[]; committed: boolean;
};

export type LetterState = "waiting" | "sent" | "simulated" | "failed" | "noAddress";
export type Letter = { id: number; caseId?: number | null; toName: string; address: string; subject: string; body?: string | null; state: LetterState; error?: string | null; createdAt: string; sentAt?: string | null; nextTry?: string | null };
export type LetterPage = { simulated: boolean; redirectTo: string; problems: number; total: number; pageSize: number; items: Letter[] };
