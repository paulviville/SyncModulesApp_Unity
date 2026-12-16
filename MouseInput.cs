#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>Bindings of a MouseInput.</summary>
public class MouseBindings
{
	/// <summary>Action emitted on a click ( press and release without moving ), with its ray.</summary>
	public string? Click;

	/// <summary>Key ( KeyboardEvent.key: "n", "Delete"... ) -> action name.</summary>
	public Dictionary<string, string> Keys = new ( );
}

/// <summary>
/// Mouse and keyboard device: pointer events with the ray under the cursor, an action on click,
/// actions on keys ( ignored while typing in a field ). Port of MouseInput.js over the Input System.
/// </summary>
public class MouseInput : IInputDevice
{
	/// <summary>Pixels moved between press and release.</summary>
	public static float ClickTolerance = 4;

	private readonly Camera _camera;
	private readonly MouseBindings _bindings;
	private InputRouter? _router;
	private Vector2? _downAt; /// position of the press
	private Vector2 _lastPosition;

	/// <summary>true when the pointer is over UI: pointer events and clicks are not emitted.</summary>
	public Func<bool>? PointerBlocked;

	/// <summary>true while a text field has the focus: keys are not emitted.</summary>
	public Func<bool>? Typing;

	/// <param name="camera">camera the rays start from</param>
	/// <param name="bindings">click and keys bindings</param>
	public MouseInput ( Camera camera, MouseBindings? bindings = null )
	{
		_camera = camera;
		_bindings = bindings ?? new MouseBindings( );
	}

	public void Attach ( InputRouter router )
	{
		_router = router;
	}

	public void Update ( double time )
	{
		if ( _router == null )
			return;

		var mouse = Mouse.current;
		if ( mouse != null )
			UpdateMouse( mouse );

		var keyboard = Keyboard.current;
		if ( keyboard != null && !( Typing?.Invoke( ) ?? false ) )
			UpdateKeys( keyboard );
	}

	private void UpdateMouse ( Mouse mouse )
	{
		Vector2 position = mouse.position.ReadValue( );
		bool blocked = PointerBlocked?.Invoke( ) ?? false;

		if ( mouse.leftButton.wasPressedThisFrame && !blocked )
		{
			_downAt = position;
			EmitPointer( position, "down" );
		}
		else if ( mouse.leftButton.wasReleasedThisFrame && _downAt != null )
		{
			EmitPointer( position, "up" );

			Vector2 downAt = _downAt.Value;
			_downAt = null;
			if ( _bindings.Click != null && ( position - downAt ).magnitude <= ClickTolerance )
				_router!.EmitAction( new ActionEvent( _bindings.Click, "mouse", RayOf( position ) ) );
		}
		else if ( position != _lastPosition && !blocked )
			EmitPointer( position, "move" );

		_lastPosition = position;
	}

	private void UpdateKeys ( Keyboard keyboard )
	{
		foreach ( var binding in _bindings.Keys )
		{
			var key = KeyOf( keyboard, binding.Key );
			if ( key != null && key.wasPressedThisFrame )
				_router!.EmitAction( new ActionEvent( binding.Value, "keyboard" ) );
		}
	}

	private void EmitPointer ( Vector2 position, string phase )
	{
		_router!.EmitPointer( new PointerEvent( "mouse", phase, RayOf( position ) ) );
	}

	private Ray RayOf ( Vector2 position )
	{
		return _camera.ScreenPointToRay( position );
	}

	/// <param name="keyboard">keyboard</param>
	/// <param name="name">KeyboardEvent.key value</param>
	/// <returns>key control, null if unknown</returns>
	private static KeyControl? KeyOf ( Keyboard keyboard, string name )
	{
		if ( name.Length == 1 )
		{
			char c = char.ToLowerInvariant( name[ 0 ] );
			if ( c >= 'a' && c <= 'z' )
				return keyboard[ ( Key ) ( ( int ) Key.A + ( c - 'a' ) ) ];
			if ( c >= '0' && c <= '9' )
				return keyboard[ c == '0' ? Key.Digit0 : ( Key ) ( ( int ) Key.Digit1 + ( c - '1' ) ) ];
			if ( c == ' ' )
				return keyboard.spaceKey;
		}

		return name switch
		{
			"Delete"     => keyboard.deleteKey,
			"Backspace"  => keyboard.backspaceKey,
			"Enter"      => keyboard.enterKey,
			"Escape"     => keyboard.escapeKey,
			"Tab"        => keyboard.tabKey,
			"ArrowUp"    => keyboard.upArrowKey,
			"ArrowDown"  => keyboard.downArrowKey,
			"ArrowLeft"  => keyboard.leftArrowKey,
			"ArrowRight" => keyboard.rightArrowKey,
			_            => null
		};
	}
}
