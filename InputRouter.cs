#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Named action emitted by a device.</summary>
public class ActionEvent
{
	/// <summary>Action name, from the device bindings.</summary>
	public string Name;

	/// <summary>"mouse", "keyboard", "left", "right"...</summary>
	public string Source;

	/// <summary>Pointing ray of the source, world space ( Unity ).</summary>
	public Ray? Ray;

	public ActionEvent ( string name, string source, Ray? ray = null )
	{
		Name   = name;
		Source = source;
		Ray    = ray;
	}
}

/// <summary>Pointer event: down, move or up with its ray.</summary>
public class PointerEvent
{
	public string Source;

	/// <summary>"down", "move" or "up".</summary>
	public string Phase;

	/// <summary>World space ( Unity ).</summary>
	public Ray Ray;

	public PointerEvent ( string source, string phase, Ray ray )
	{
		Source = source;
		Phase  = phase;
		Ray    = ray;
	}
}

/// <summary>Pose of a tracked target, module space.</summary>
public class Pose
{
	public double[] Translation = { 0, 0, 0 };

	/// <summary>Quaternion.</summary>
	public double[] Rotation = { 0, 0, 0, 1 };
}

/// <summary>A device emitting through an InputRouter.</summary>
public interface IInputDevice
{
	/// <summary>The device emits through the router.</summary>
	void Attach ( InputRouter router );

	/// <summary>Once per frame.</summary>
	void Update ( double time );
}

/// <summary>
/// Turns the devices input into abstract intents: named actions, named axes, pointers and poses.
/// Port of InputRouter.js. Apps listen to intents, never to devices: the bindings ( button or key ->
/// action name ) belong to the devices, set by the client.
///
/// Every On* method returns its unsubscribe.
/// </summary>
public class InputRouter
{
	private readonly List<IInputDevice> _devices = new ( );
	private readonly Dictionary<string, List<Action<ActionEvent>>> _actions = new ( );
	private readonly Dictionary<string, List<Action<double, double, string>>> _axes = new ( );
	private readonly Dictionary<string, List<Action<Pose>>> _poses = new ( );
	private readonly List<Action<PointerEvent>> _pointers = new ( );

	/// <param name="devices">devices</param>
	/// <param name="stage">updates the devices each frame, before the apps</param>
	public InputRouter ( IEnumerable<IInputDevice>? devices = null, Stage? stage = null )
	{
		if ( devices != null )
			foreach ( var device in devices )
				AddDevice( device );
		stage?.AddFrameCallback( time => Update( time ) );
	}

	public void AddDevice ( IInputDevice device )
	{
		_devices.Add( device );
		device.Attach( this );
	}

	/// <param name="time">ms</param>
	public void Update ( double time )
	{
		foreach ( var device in _devices.ToArray( ) )
			device.Update( time );
	}

	public Action OnAction ( string name, Action<ActionEvent> callback ) => Subscribe( _actions, name, callback );

	/// <param name="callback">function( x, y, source ), x, y in -1..1</param>
	public Action OnAxis ( string name, Action<double, double, string> callback ) => Subscribe( _axes, name, callback );

	/// <param name="target">"head", "left", "right" ( pointing ), "leftGrip", "rightGrip" ( holding )</param>
	public Action OnPose ( string target, Action<Pose> callback ) => Subscribe( _poses, target, callback );

	public Action OnPointer ( Action<PointerEvent> callback )
	{
		_pointers.Add( callback );
		return ( ) => _pointers.Remove( callback );
	}

	/// emitted by the devices

	public void EmitAction ( ActionEvent @event )
	{
		if ( _actions.TryGetValue( @event.Name, out var callbacks ) )
			foreach ( var callback in callbacks.ToArray( ) )
				callback( @event );
	}

	public void EmitAxis ( string name, double x, double y, string source )
	{
		if ( _axes.TryGetValue( name, out var callbacks ) )
			foreach ( var callback in callbacks.ToArray( ) )
				callback( x, y, source );
	}

	public void EmitPose ( string target, Pose pose )
	{
		if ( _poses.TryGetValue( target, out var callbacks ) )
			foreach ( var callback in callbacks.ToArray( ) )
				callback( pose );
	}

	public void EmitPointer ( PointerEvent @event )
	{
		foreach ( var callback in _pointers.ToArray( ) )
			callback( @event );
	}

	private static Action Subscribe<T> ( Dictionary<string, List<T>> map, string key, T callback )
	{
		if ( !map.TryGetValue( key, out var callbacks ) )
		{
			callbacks = new List<T>( );
			map[ key ] = callbacks;
		}
		callbacks.Add( callback );

		return ( ) => callbacks.Remove( callback );
	}
}
