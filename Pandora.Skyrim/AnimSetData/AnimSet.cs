// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using Pandora.API.Patch.Skyrim64.AnimSetData;
using Pandora.Core.Extensions;

namespace Pandora.Skyrim.AnimSetData;

public class AnimSet : IAnimSet
{
	public AnimSet(
		string versionName,
		int numTriggers,
		int numConditions,
		int numAttackEntries,
		int numAnimationInfos,
		IList<string> triggers,
		IList<ISetCondition> conditions,
		IList<ISetAttackEntry> attackEntries,
		IList<ISetCachedAnimInfo> animInfos
	)
	{
		VersionName = versionName;
		NumTriggers = numTriggers;
		NumConditions = numConditions;
		NumAttackEntries = numAttackEntries;
		NumAnimationInfos = numAnimationInfos;
		Triggers = triggers;
		Conditions = conditions;
		AttackEntries = attackEntries;
		AnimInfos = animInfos;
	}

	public string VersionName { get; private set; } = "V3";
	public int NumTriggers { get; private set; } = 0;

	public int NumConditions { get; private set; } = 0;

	public int NumAttackEntries { get; private set; } = 0;

	public int NumAnimationInfos { get; private set; } = 0;

	public IList<string> Triggers { get; private set; } = [];

	public IList<ISetCondition> Conditions { get; private set; } = [];

	public IList<ISetAttackEntry> AttackEntries { get; private set; } = [];

	public IList<ISetCachedAnimInfo> AnimInfos { get; private set; } = [];

	public void AddAnimInfo(ISetCachedAnimInfo animInfo) => AnimInfos.Add(animInfo);

	public void ReplaceContents(
		IList<string> triggers,
		IList<ISetCondition> conditions,
		IList<ISetAttackEntry> attackEntries,
		IList<ISetCachedAnimInfo> animInfos
	)
	{
		Triggers = triggers;
		Conditions = conditions;
		AttackEntries = attackEntries;
		AnimInfos = animInfos;
		SyncCounts();
	}

	public static bool TryRead(StreamReader reader, [NotNullWhen(true)] out IAnimSet? animSet)
	{
		animSet = null;
		if (!reader.TryReadLine(out var versionName))
		{
			return false;
		}

		if (!int.TryParse(reader.ReadLineOrEmpty(), out int numTriggers))
		{
			return false;
		}
		string[] triggers = new string[numTriggers];
		for (int i = 0; i < numTriggers; i++)
		{
			if (!reader.TryReadLine(out var value))
			{
				return false;
			}
			triggers[i] = value;
		}

		if (!int.TryParse(reader.ReadLineOrEmpty(), out int numConditions))
		{
			return false;
		}
		List<ISetCondition> conditions = new(numConditions);
		for (int i = 0; i < numConditions; i++)
		{
			if (!SetCondition.TryRead(reader, out var value))
			{
				return false;
			}
			conditions.Add(value);
		}

		if (!int.TryParse(reader.ReadLineOrEmpty(), out int numAttacks))
		{
			return false;
		}
		List<ISetAttackEntry> attacks = new(numAttacks);
		for (int i = 0; i < numAttacks; i++)
		{
			if (!SetAttackEntry.TryRead(reader, out var value))
			{
				return false;
			}
			attacks.Add(value);
		}

		if (!int.TryParse(reader.ReadLineOrEmpty(), out int numAnimationInfos))
		{
			return false;
		}
		List<ISetCachedAnimInfo> animationInfos = new(numAnimationInfos);
		for (int i = 0; i < numAnimationInfos; i++)
		{
			if (!SetCachedAnimInfo.TryRead(reader, out var value))
			{
				return false;
			}
			animationInfos.Add(value);
		}

		animSet = new AnimSet(
			versionName,
			numTriggers,
			numConditions,
			numAttacks,
			numAnimationInfos,
			triggers,
			conditions,
			attacks,
			animationInfos
		);
		return true;
	}

	private void SyncCounts()
	{
		NumTriggers = Triggers.Count;
		NumConditions = Conditions.Count;
		NumAttackEntries = AttackEntries.Count;
		NumAnimationInfos = AnimInfos.Count;
	}

	public override string ToString()
	{
		SyncCounts();

		StringBuilder sb = new();

		sb.AppendCrlfLine(VersionName);

		sb.AppendCrlfLine(NumTriggers.ToString());
		if (NumTriggers > 0)
		{
			sb.AppendJoin("\r\n", Triggers).AppendCrlfLine();
		}

		sb.AppendCrlfLine(NumConditions.ToString());
		if (NumConditions > 0)
		{
			sb.AppendJoin("", Conditions);
		}

		sb.AppendCrlfLine(NumAttackEntries.ToString());
		if (NumAttackEntries > 0)
		{
			sb.AppendJoin("\r\n", AttackEntries).AppendCrlfLine();
		}

		sb.AppendCrlfLine(NumAnimationInfos.ToString());
		if (NumAnimationInfos > 0)
		{
			sb.AppendJoin("", AnimInfos);
		}

		return sb.ToString();
	}
}
