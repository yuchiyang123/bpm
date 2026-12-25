namespace Bpm.Api.Components;

public abstract class StaticModule : ComponentModule { public override ComponentKind Kind => ComponentKind.Static; }
public sealed class HeadingModule : StaticModule { public override string Type => "heading"; }
public sealed class ParagraphModule : StaticModule { public override string Type => "paragraph"; }
public sealed class DividerModule : StaticModule { public override string Type => "divider"; }
public sealed class ButtonModule : StaticModule { public override string Type => "button"; }

public abstract class ContainerModule : ComponentModule { public override ComponentKind Kind => ComponentKind.Container; }
public sealed class SectionModule : ContainerModule { public override string Type => "section"; }
public sealed class ColumnsModule : ContainerModule { public override string Type => "columns"; }
