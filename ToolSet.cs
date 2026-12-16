#nullable enable

/// <summary>
/// Transform gizmos of a Stage. Port of ToolSet.js: the tool fits the selected module. Mouse drives the
/// gizmo directly, other pointers ( XR rays ) through Pointer. The stage orbit controls are disabled
/// while dragging. The glTF node tool ( SceneGraphController ) is not ported yet.
///
/// Choosing what is selected belongs to the app.
/// </summary>
public class ToolSet
{
	public static readonly string[ ] Modes = { TransformController.Translate, TransformController.Rotate, TransformController.Scale };

	private readonly TransformController _transform;
	private TransformController? _active;
	private ModuleCore? _module;

	/// <param name="stage">stage of the gizmos</param>
	public ToolSet ( Stage stage )
	{
		_transform = new TransformController( stage.Camera );
		_transform.Object3D.transform.SetParent( stage.Scene.transform, false );
		_transform.Helper.transform.SetParent( stage.Scene.transform, false );
		_transform.PointerBlocked = ( ) => stage.Controls.PointerBlocked?.Invoke( ) ?? false;
		_transform.DraggingChanged += dragging => stage.Controls.Enabled = !dragging;

		stage.AddFrameCallback( _ => _transform.Update( ) );
	}

	/// <summary>Selected module, null if none.</summary>
	public ModuleCore? Module => _module;

	/// <summary>Tool of the selected module, null if none.</summary>
	public TransformController? Active => _active;

	/// <summary>A gizmo is dragged or hovered: a click belongs to it.</summary>
	public bool Busy => _active != null && ( _active.Dragging || _active.Axis != null );

	/// <summary>Attaches the fitting gizmo, none for null or a module without transform.</summary>
	public void Select ( ModuleCore? module )
	{
		_module = module;
		_transform.SetModule( null );
		_active = null;

		if ( module is TransformModule )
		{
			_transform.SetModule( module );
			_active = _transform;
		}
		else
			_module = null;
	}

	/// <summary>translate -> rotate ( local space ) -> scale -> translate</summary>
	public void CycleMode ( )
	{
		var tool = _active;
		if ( tool == null )
			return;

		int index = System.Array.IndexOf( Modes, tool.Mode );
		string mode = Modes[ ( index + 1 ) % Modes.Length ];
		tool.SetMode( mode );
		tool.SetSpace( mode == TransformController.Rotate ? TransformController.Local : TransformController.World );
	}

	/// <summary>Drives the active gizmo with a ray ( XR controllers ).</summary>
	public void Pointer ( PointerEvent @event )
	{
		var tool = _active;
		if ( tool == null )
			return;

		switch ( @event.Phase )
		{
			case "down":
				tool.PointerDown( @event.Ray );
				break;
			case "up":
				tool.PointerUp( @event.Ray );
				break;
			case "move":
				tool.PointerHover( @event.Ray );
				tool.PointerMove( @event.Ray );
				break;
		}
	}
}
