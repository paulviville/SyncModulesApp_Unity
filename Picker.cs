#nullable enable
using System;
using UnityEngine;

/// <summary>Filter of Picker.Pick.</summary>
public class PickFilter
{
	/// <summary>Module types that can be picked, any module if null.</summary>
	public string[]? Types;

	/// <summary>Locked modules cannot be picked.</summary>
	public bool SkipLocked = true;

	public float MaxDistance = float.PositiveInfinity;
}

/// <summary>Result of Picker.Pick.</summary>
public class PickResult
{
	public ModuleCore Module;
	public float Distance;

	/// <summary>World space ( Unity ).</summary>
	public Vector3 Point;

	public PickResult ( ModuleCore module, float distance, Vector3 point )
	{
		Module   = module;
		Distance = distance;
		Point    = point;
	}
}

/// <summary>
/// Spatial queries on the views of a ViewsRegistry. Port of Picker.js, with Unity physics: only views
/// with colliders are hit ( meshes, not lines or helpers ), inactive objects are ignored.
/// A hit belongs to the closest view above the hit collider whose module passes the filter.
/// </summary>
public class Picker
{
	private readonly ViewsRegistry _viewsRegistry;

	/// <param name="viewsRegistry">views to pick from</param>
	public Picker ( ViewsRegistry viewsRegistry )
	{
		_viewsRegistry = viewsRegistry;
	}

	/// <summary>Closest module hit by a ray.</summary>
	/// <param name="ray">world space</param>
	/// <param name="filter">filter, any unlocked module if null</param>
	/// <returns>hit, null if none</returns>
	public PickResult? Pick ( Ray ray, PickFilter? filter = null )
	{
		filter ??= new PickFilter( );

		var hits = Physics.RaycastAll( ray, filter.MaxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore );
		Array.Sort( hits, ( a, b ) => a.distance.CompareTo( b.distance ) );

		foreach ( var hit in hits )
		{
			var module = ModuleOf( hit.collider.transform, filter );
			if ( module != null )
				return new PickResult( module, hit.distance, hit.point );
		}

		return null;
	}

	/// <returns>module of the closest view above the object passing the filter, null if none or outside the registry</returns>
	private ModuleCore? ModuleOf ( Transform transform, PickFilter filter )
	{
		var registryModule = _viewsRegistry.Module;
		var root = _viewsRegistry.Transform;

		ModuleCore? found = null;
		for ( var node = transform; node != null; node = node.parent )
		{
			if ( node == root )
				return found;

			var module = node.GetComponent<ViewNode>( )?.Module;
			if ( found != null || module == null || module == registryModule )
				continue;

			if ( filter.Types != null && Array.IndexOf( filter.Types, module.Type ) < 0 )
				continue;

			if ( filter.SkipLocked && module.Lock )
				return null;

			found = module;
		}

		/// not under the registry
		return null;
	}
}
