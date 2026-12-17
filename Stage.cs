#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Options of a Stage.</summary>
public class StageOptions
{
	/// <summary>
	/// Clear color. Null ( default ) keeps the camera's own clear settings, the Unity skybox.
	/// The JS Stage defaults to 0xcccccc: pass new Color32( 0xcc, 0xcc, 0xcc, 0xff ) to match it.
	/// </summary>
	public Color? Background;

	/// <summary>Axes and grid helpers.</summary>
	public bool Debug;
}

/// <summary>
/// Rendering of a ClientSession: camera, lights, the views of the modules, the frame loop and an orbit
/// camera. Port of Stage.js. Never creates nor changes modules, besides the camera module set on controls.
///
/// Each frame ( StageLoop.Update ): the session network events ( Poll ), the frame callbacks ( input,
/// apps ) in their order of addition, then the orbit controls. Unity renders the camera itself.
/// </summary>
public class Stage
{
	private readonly ClientSession _session;
	private readonly GameObject _root;
	private readonly Camera _camera;
	private readonly CameraController _controls;
	private readonly ViewsRegistry _viewsRegistry;
	private readonly Picker _picker;
	private readonly List<Action<double>> _frameCallbacks = new ( );
	private readonly StageLoop _loop;

	/// <param name="session">rendered session</param>
	/// <param name="camera">camera to use, a new one if null</param>
	/// <param name="options">background, debug</param>
	public Stage ( ClientSession session, Camera? camera = null, StageOptions? options = null )
	{
		options ??= new StageOptions( );
		_session = session;

		_root = new GameObject( "Stage" );
		ViewCore.Debug = options.Debug;

		if ( camera == null )
		{
			var cameraObject = new GameObject( "StageCamera" );
			cameraObject.transform.SetParent( _root.transform, false );
			camera = cameraObject.AddComponent<Camera>( );
		}
		_camera = camera;
		if ( options.Background is Color background )
		{
			_camera.clearFlags = CameraClearFlags.SolidColor;
			_camera.backgroundColor = background;
		}
		_camera.fieldOfView = 50;
		_camera.nearClipPlane = 0.1f;
		_camera.farClipPlane = 100;
		/// three.js ( -2, 3, -3 )
		_camera.transform.position = Coords.ToPosition( new double[ ] { -2, 3, -3 } );
		_controls = new CameraController( _camera );

		/// three.js AmbientLight( 0xffffff, 0.3 ) and PointLight( 0xffffff, 120 ) at ( -2, 3, -4 )
		AmbientLightView.BaseAmbient = new Color( 0.3f, 0.3f, 0.3f );
		AmbientLightView.Apply( );
		var pointLightObject = new GameObject( "StagePointLight" );
		pointLightObject.transform.SetParent( _root.transform, false );
		pointLightObject.transform.position = Coords.ToPosition( new double[ ] { -2, 3, -4 } );
		var pointLight = pointLightObject.AddComponent<Light>( );
		pointLight.type = LightType.Point;
		pointLight.intensity = 120 * LightView.PunctualIntensityScale;
		pointLight.range = PointLightView.InfiniteRange;

		if ( options.Debug )
		{
			DebugLines.Axes( ).transform.SetParent( _root.transform, false );
			DebugLines.Grid( ).transform.SetParent( _root.transform, false );
		}

		_viewsRegistry = new ViewsRegistry( session.ModulesRegistry );
		_viewsRegistry.Transform.SetParent( _root.transform, false );
		_picker = new Picker( _viewsRegistry );

		_loop = _root.AddComponent<StageLoop>( );
		_loop.Stage = this;
		_loop.enabled = false;
	}

	public ClientSession Session => _session;

	/// <summary>Root GameObject of the stage ( scene ).</summary>
	public GameObject Scene => _root;

	public Camera Camera => _camera;

	/// <summary>Orbit controls, SetModule to sync the camera.</summary>
	public CameraController Controls => _controls;

	public ViewsRegistry ViewsRegistry => _viewsRegistry;

	public Picker Picker => _picker;

	/// <param name="ray">world space</param>
	/// <param name="filter">filter</param>
	/// <returns>hit, null if none</returns>
	public PickResult? Pick ( Ray ray, PickFilter? filter = null )
	{
		return _picker.Pick( ray, filter );
	}

	/// <returns>view of the module, null if none</returns>
	public ViewCore? GetView ( ModuleCore module )
	{
		return _viewsRegistry.GetView( module.UUID );
	}

	/// <summary>Shows or hides the view of a module, here only.</summary>
	public void SetViewVisible ( ModuleCore module, bool visible )
	{
		var view = GetView( module );
		if ( view != null )
			view.Visible = visible;
	}

	/// <summary>Called each frame, in order of addition.</summary>
	/// <param name="callback">function( time ), ms</param>
	/// <returns>removes the callback</returns>
	public Action AddFrameCallback ( Action<double> callback )
	{
		_frameCallbacks.Add( callback );
		return ( ) => _frameCallbacks.Remove( callback );
	}

	public void Start ( )
	{
		_loop.enabled = true;
	}

	public void Stop ( )
	{
		_loop.enabled = false;
	}

	/// <summary>One frame: network, callbacks, controls.</summary>
	/// <param name="time">ms</param>
	internal void Animate ( double time )
	{
		_session.Poll( );

		foreach ( var callback in _frameCallbacks.ToArray( ) )
			callback( time );

		_controls.Update( );
	}
}

/// <summary>Frame loop of a Stage ( renderer.setAnimationLoop ).</summary>
public class StageLoop : MonoBehaviour
{
	internal Stage? Stage;

	private void Update ( )
	{
		Stage?.Animate( Time.timeAsDouble * 1000 );
	}
}
