// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

using HKX2E;
using Pandora.API.Patch.Skyrim64;
using Pandora.Skyrim.AnimSetData;
using Pandora.Skyrim.Hkx.Packfile;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Pandora.Skyrim.Format.FNIS;

public class PairedAnimation : BasicAnimation
{
	private static readonly hkbVariableBindingSetBinding SyncedBinding = new()
	{
		bindingType = (sbyte)BindingType.BINDING_TYPE_VARIABLE,
		bitIndex = -1,
		variableIndex = 51, //bIsSynced
		memberPath = "isActive",
	};
	public float duration = 0.0f;
	public PairedAnimation(Match match)
		: base(FNISAnimType.Paired, match) { }

	public PairedAnimation(
		FNISAnimType templateType,
		FNISAnimFlags flags,
		string graphEvent,
		string animationFilePath,
		List<string> animationObjectNames,
		float animationDuration
	)
		: base(templateType, flags, graphEvent, animationFilePath, animationObjectNames) 
	
	{
		duration = animationDuration;
	}

	public override void BuildAnimation(
		DirectoryInfo templateFolder,
		IFNISAnimationListBuildContext context
	)
	{
		base.BuildAnimation(templateFolder, context);
		var animSetData = context.TargetProject.AnimSetData;
		var inputDirectory = context.TargetProject.ProjectFile.InputHandle.DirectoryName;
		if (animSetData == null || inputDirectory == null)
		{
			return;
		}
		var folderPath = Path.Join(
			"meshes",
			Path.GetRelativePath(templateFolder.FullName, inputDirectory).ToLowerInvariant(),
			"animations",
			context.ModInfo.Name
		);
		var animationName = Path.GetFileNameWithoutExtension(AnimationFilePath);
		foreach (var animset in animSetData.AnimSets)
		{
			animset.AddAnimInfo(new SetCachedAnimInfo().Encode(folderPath, animationName));
		}
	}

	public override bool BuildBehavior(IFNISAnimationListBuildContext buildContext)
	{
		var project = buildContext.TargetProject;
		var projectManager = buildContext.ProjectManager;
		var modInfo = buildContext.ModInfo;

		if (
			!base.BuildBehavior(buildContext)
			|| !project.TryLookupPackFile("0_master", out var targetPackFile)
			|| targetPackFile is not PackFileGraph graph
		) //only supports humanoids as FNIS does
		{
			return false;
		}
		int eventId = graph.AddDefaultEvent("pa_" + GraphEvent);
		int eventIdTarget = graph.AddDefaultEvent(GraphEvent);
		{
			hkbClipGenerator pairedClipGenerator = new()
			{
				name = "pa_" + GraphEvent,
				animationName = AnimationFilePath,
				animationBindingIndex = -1,
				playbackSpeed = 1.0f,
				enforcedDuration = duration,
				//triggers = new hkbClipTriggerArray() { triggers = [ new hkbClipTrigger() { acyclic = false, isAnnotation = false, relativeToEndOfClip = false, localTime = 0.0f, _event = new hkbEventProperty() { id = graph.AddDefaultEvent("pa_" + GraphEvent), payload = null } } ] }
			};
			hkbStateMachine pairedBehaviorStateMachine = graph.GetPushedObjectAs<hkbStateMachine>(
				"#0724"
			);
			string uniqueStateInfoName = $"{modInfo.Code}_pa_{GraphEvent}_State";
			int stateId = uniqueStateInfoName.GetHashCode()^Hash;
			BSSynchronizedClipGenerator pairedSyncClipGenerator = new()
			{
				name = "pa_" + GraphEvent,
				pClipGenerator = pairedClipGenerator,
				SyncAnimPrefix = "2_",
				bSyncClipIgnoreMarkPlacement = false,
				fGetToMarkTime = 0.0f,
				fMarkErrorThreshold = 0.1f,
				bLeadCharacter = true,
				bReorientSupportChar = true,
				bApplyMotionFromRoot = false,
				sAnimationBindingIndex = -1,
			};
			hkbVariableBindingSet bindingSet = new() { bindings = [SyncedBinding] };


			hkbStateMachineStateInfo pairedGroupStateInfo = new()
			{
				name = "pa_" + GraphEvent,
				generator = pairedSyncClipGenerator,
				stateId = stateId,
				variableBindingSet = bindingSet,
				//enterNotifyEvents = new hkbStateMachineEventPropertyArray() { events = [new hkbEventProperty() { id = eventIdTarget }] }
			};
			pairedGroupStateInfo.SetDefault();
			lock (pairedBehaviorStateMachine.states)
			{
				pairedBehaviorStateMachine.states.Add(pairedGroupStateInfo);
			}
			
			lock (pairedBehaviorStateMachine.wildcardTransitions)
			{
				pairedBehaviorStateMachine.wildcardTransitions.transitions.Add(new hkbStateMachineTransitionInfo()
				{
					eventId = eventId,
					toStateId = stateId,
					flags = (short)(TransitionFlags.FLAG_DISABLE_CONDITION | TransitionFlags.FLAG_IS_GLOBAL_WILDCARD | TransitionFlags.FLAG_IS_LOCAL_WILDCARD),
					triggerInterval = new hkbStateMachineTimeInterval()
					{
						enterEventId = -1,
						exitEventId = -1
					},
					initiateInterval = new hkbStateMachineTimeInterval()
					{
						enterEventId = -1,
						exitEventId = -1
					}
				});
			}
		}
		{
			
			hkbClipGenerator pairedClipGenerator = new()
			{
				name = GraphEvent,
				animationName = AnimationFilePath,
				animationBindingIndex = -1,
				playbackSpeed = 1.0f,
				enforcedDuration = duration,
				//triggers = new hkbClipTriggerArray() { triggers = [ new hkbClipTrigger() { acyclic = false, isAnnotation = false, relativeToEndOfClip = false, localTime = 0.0f, _event = new hkbEventProperty() { id = graph.AddDefaultEvent("pa_" + GraphEvent), payload = null } } ] }
			};
			hkbStateMachine pairedBehaviorStateMachine = graph.GetPushedObjectAs<hkbStateMachine>(
				"#0724"
			);
			string uniqueStateInfoName = $"{modInfo.Code}_{GraphEvent}_State";
			int stateId = uniqueStateInfoName.GetHashCode() ^ Hash;
			BSSynchronizedClipGenerator pairedSyncClipGenerator = new()
			{
				name = GraphEvent,
				pClipGenerator = pairedClipGenerator,
				SyncAnimPrefix = "\u2400",
				bSyncClipIgnoreMarkPlacement = false,
				fGetToMarkTime = 0.0f,
				fMarkErrorThreshold = 0.1f,
				bLeadCharacter = false,
				bReorientSupportChar = true,
				bApplyMotionFromRoot = false,
				sAnimationBindingIndex = -1,
			};
			hkbVariableBindingSet bindingSet = new() { bindings = [SyncedBinding] };


			hkbStateMachineStateInfo pairedGroupStateInfo = new()
			{
				name = GraphEvent,
				generator = pairedSyncClipGenerator,
				stateId = stateId,
				variableBindingSet = bindingSet,
				
				
			};
			pairedGroupStateInfo.SetDefault();
			lock (pairedBehaviorStateMachine.states)
			{
				pairedBehaviorStateMachine.states.Add(pairedGroupStateInfo);
			}
			lock (pairedBehaviorStateMachine.wildcardTransitions)
			{
				pairedBehaviorStateMachine.wildcardTransitions.transitions.Add(new hkbStateMachineTransitionInfo()
				{
					eventId = eventIdTarget,
					toStateId = stateId,
					flags = (short)(TransitionFlags.FLAG_DISABLE_CONDITION | TransitionFlags.FLAG_IS_GLOBAL_WILDCARD | TransitionFlags.FLAG_IS_LOCAL_WILDCARD),
					triggerInterval = new hkbStateMachineTimeInterval()
					{
						enterEventId = -1,
						exitEventId = -1
					},
					initiateInterval = new hkbStateMachineTimeInterval()
					{
						enterEventId = -1,
						exitEventId = -1
					}
				});
			}
		}

		
		
		

		if (
			!project.TryLookupPackFile("mt_behavior", out var mt_behavior_file)
			|| mt_behavior_file is not PackFileGraph mt_graph
		) //only supports humanoids as FNIS does
		{
			return false;
		}
		{
			mt_graph.AddDefaultEvent("pa_" + GraphEvent);
			mt_graph.AddDefaultEvent(GraphEvent);
		}
		return true;
	}
}