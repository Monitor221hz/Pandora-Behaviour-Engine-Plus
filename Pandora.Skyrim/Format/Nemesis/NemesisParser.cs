// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Pandora.API.Patch;
using Pandora.API.Patch.Skyrim64;
using Pandora.Skyrim.Hkx.Changes;
using XmlCake.Linq;
using XmlCake.Linq.Expressions;

namespace Pandora.Skyrim.Format.Nemesis;

public class NemesisParser
{
	private static int CountNormalizedWhitespace(string value)
	{
		if (string.IsNullOrEmpty(value))
			return 0;

		int start = 0;
		int end = value.Length - 1;

		while (start <= end && char.IsWhiteSpace(value[start]))
			start++;

		while (end >= start && char.IsWhiteSpace(value[end]))
			end--;

		if (start > end)
			return 0;

		int count = 0;
		bool isInWhitespaceRun = false;

		for (int i = start; i <= end; i++)
		{
			if (char.IsWhiteSpace(value[i]))
			{
				if (!isInWhitespaceRun)
				{
					count++;
					isInWhitespaceRun = true;
				}
			}
			else
			{
				count++;
				isInWhitespaceRun = false;
			}
		}

		return count;
	}

	/// <summary>
	/// Length of the text before an edit as it reads when that edit is applied. An earlier edit block in the
	/// same text counts as applied or not by change order (Remove, Insert, Replace), never as both its old
	/// and its new text.
	/// </summary>
	private static int CountSkipChars(XNode? node, IPackFileChange.ChangeType current)
	{
		int count = 0;
		int? blockText = null; // inside an earlier edit block, walking backwards
		int? blockOld = null;
		while (node != null && node.NodeType != XmlNodeType.Element)
		{
			if (node is XText text)
			{
				int length = CountNormalizedWhitespace(text.Value);
				if (blockText.HasValue)
					blockText += length;
				else
					count += length;
			}
			else if (node is XComment comment)
			{
				string marker = comment.Value.Trim();
				if (marker == "CLOSE")
				{
					blockText = 0;
					blockOld = null;
				}
				else if (marker == "ORIGINAL" && blockText.HasValue)
				{
					blockOld = blockText;
					blockText = 0;
				}
				else if (marker.EndsWith("OPEN", StringComparison.Ordinal) && blockText.HasValue)
				{
					count += BlockLength(blockText.Value, blockOld, current);
					blockText = null;
					blockOld = null;
				}
			}
			node = node.PreviousNode;
		}
		return count;
	}

	// An insert has no ORIGINAL text, a remove has no new text.
	private static int BlockLength(
		int newLength,
		int? originalLength,
		IPackFileChange.ChangeType current
	)
	{
		if (originalLength is null)
			return current == IPackFileChange.ChangeType.Remove ? 0 : newLength;
		if (newLength == 0)
			return 0;
		return current == IPackFileChange.ChangeType.Replace ? newLength : originalLength.Value;
	}

	private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger(); //to do: move logger into inheritable base class

	private static readonly XSkipWrapExpression ReplacePattern = new(
		new XStep(XmlNodeType.Comment, "CLOSE"),
		new XStep(XmlNodeType.Comment, "OPEN"),
		new XStep(XmlNodeType.Comment, "ORIGINAL"),
		new XStep(XmlNodeType.Comment, "CLOSE")
	);
	private static readonly XSkipWrapExpression InsertPattern = new(
		new XStep(XmlNodeType.Comment, "ORIGINAL"),
		new XStep(XmlNodeType.Comment, "OPEN"),
		new XStep(XmlNodeType.Comment, "CLOSE")
	);

	/// <summary>
	/// Parse and add a replace edit to the change owner.
	/// </summary>
	/// <param name="nodeName">The name of the node.</param>
	/// <param name="match">Assumes success</param>
	/// <param name="changeSet">The changeset to be added to.</param>
	/// <param name="lookup">The XPath lookup.</param>
	public static void ParseReplaceEdit(
		string nodeName,
		XMatch match,
		IPackFileChangeOwner changeSet,
		IXPathLookup lookup
	)
	{
		List<XNode> newNodes = [];
		int separatorIndex = match.Count;
		if (match[0].NodeType != XmlNodeType.Comment)
		{
			return;
		}
		XNode? previousNode = match[0].PreviousNode;

		for (int i = 1; i < separatorIndex; i++)
		{
			XNode node = match[i];

			if (node.NodeType == XmlNodeType.Comment)
			{
				separatorIndex = i;
				break;
			}
			newNodes.Add(node);
		}

		if (newNodes.Count > 0)
		{
			for (int i = separatorIndex + 1; i < match.Count - 1; i++)
			{
				XNode node = match[i];
				XNode newNode = newNodes[i - separatorIndex - 1];
				switch (node.NodeType)
				{
					case XmlNodeType.Text:
						int skipCharCount = CountSkipChars(
							newNode.PreviousNode?.PreviousNode,
							IPackFileChange.ChangeType.Replace
						);
						string oldText = ((XText)node).Value;
						string newText = ((XText)newNode).Value;
						//packFile.Editor.QueueReplaceText(lookup.LookupPath(node), ((XText)node).Value, ((XText)newNodes[i - separatorIndex - 1]).Value);

						changeSet.AddChange(
							new ReplaceTextChange(
								nodeName,
								lookup.LookupPath(node),
								skipCharCount,
								oldText,
								newText
							)
						);
						//lock (packFile.edits) packFile.edits.AddChange(new ReplaceTextChange(lookup.LookupPath(node), ((XText)node).Value, ((XText)newNodes[i - separatorIndex - 1]).Value,modInfo));
						break;

					case XmlNodeType.Element:
						//packFile.Editor.QueueReplaceElement(lookup.LookupPath(node), (XElement)newNodes[i - separatorIndex - 1]);
						changeSet.AddChange(
							new ReplaceElementChange(
								nodeName,
								lookup.LookupPath(newNode),
								(XElement)newNode
							)
						);
						//lock (packFile.edits) packFile.edits.AddChange(new ReplaceElementChange(lookup.LookupPath(node), (XElement)newNodes[i - separatorIndex - 1],modInfo));
						break;
					default:
						break;
				}
			}
			return;
		}
		for (int i = separatorIndex + 1; i < match.Count - 1; i++)
		{
			XNode node = match[i];
			switch (node.NodeType)
			{
				case XmlNodeType.Text:
					int skipCharCount = CountSkipChars(
						previousNode,
						IPackFileChange.ChangeType.Remove
					);
					previousNode = null;
					var targetText = ((XText)node).Value;
					changeSet.AddChange(
						new RemoveTextChange(
							nodeName,
							lookup.LookupPath(node),
							targetText,
							skipCharCount
						)
					);
					break;
				case XmlNodeType.Element:
					//packFile.Editor.QueueRemoveElement(lookup.LookupPath(node));
					changeSet.AddChange(new RemoveElementChange(nodeName, lookup.LookupPath(node)));
					//lock (packFile.edits) packFile.edits.AddChange(new RemoveElementChange(lookup.LookupPath(node),modInfo));
					break;
				default:
					break;
			}
		}
	}

	public static void ParseInsertEdit(
		string nodeName,
		XMatch match,
		IPackFileChangeOwner changeSet,
		IXPathLookup lookup
	)
	{
		List<XNode> newNodes = match.nodes;
		XNode? previousNode;
		XNode? nextNode = newNodes.Last().NextNode;

		newNodes.RemoveAt(0);
		newNodes.RemoveAt(newNodes.Count - 1);
		bool isTextInsert = nextNode != null && nextNode.NodeType == XmlNodeType.Text;

		foreach (XNode node in newNodes)
		{
			string nodePath = lookup.LookupPath(node);
			switch (node.NodeType)
			{
				case XmlNodeType.Text:

					if (!isTextInsert)
					{
						changeSet.AddChange(
							new AppendTextChange(nodeName, nodePath, ((XText)node).Value)
						);
						break;
					}
					int skipCharCount = CountSkipChars(
						node.PreviousNode?.PreviousNode,
						IPackFileChange.ChangeType.Insert
					);
					changeSet.AddChange(
						new InsertTextChange(nodeName, nodePath, skipCharCount, ((XText)node).Value)
					);
					break;
				case XmlNodeType.Element:

					changeSet.AddChange(
						new AppendElementChange(
							nodeName,
							nodePath.Substring(0, nodePath.LastIndexOf('/')),
							(XElement)node
						)
					);
					break;
				default:
					break;
			}
		}
	}

	public static bool MatchReplacePattern(
		string nodeName,
		IEnumerable<XNode> nodes,
		IPackFileChangeOwner changeSet,
		IXPathLookup lookup
	)
	{
		XMatchCollection matchCollection = ReplacePattern.Matches(nodes);
		if (!matchCollection.Success)
			return false;
		foreach (XMatch match in matchCollection)
		{
			if (!match.Success)
			{
				continue;
			}
			ParseReplaceEdit(nodeName, match, changeSet, lookup);
		}
		return true;
	}

	public static bool MatchInsertPattern(
		string nodeName,
		IEnumerable<XNode> nodes,
		PackFileChangeSet changeSet,
		IXPathLookup lookup
	)
	{
		XMatchCollection matchCollection = InsertPattern.Matches(nodes);
		if (!matchCollection.Success)
			return false;
		foreach (XMatch match in matchCollection)
		{
			if (!match.Success)
			{
				continue;
			}
			ParseInsertEdit(nodeName, match, changeSet, lookup);
		}
		return true;
	}

	internal static bool HasNumericMismatch(string target, string? declared)
	{
		static bool IsNumericId(string? id) =>
			id is { Length: > 1 } && id[0] == '#' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

		return target != declared && IsNumericId(target) && IsNumericId(declared);
	}

	// Nemesis patches can use "event" for the field HKX2E calls "contactEvent".
	internal static void NormalizeContactEvent(XElement element)
	{
		if ((string?)element.Attribute("class") != "BSRagdollContactListenerModifier")
			return;

		XAttribute? legacy = null;
		foreach (var field in element.Elements("hkparam"))
		{
			var name = field.Attribute("name");
			if (name?.Value == "contactEvent")
				return;
			if (name?.Value == "event")
			{
				if (legacy != null)
					return;
				legacy = name;
			}
		}
		legacy?.SetValue("contactEvent");
	}

	private static string GetTargetName(FileInfo file, XElement element, IModInfo modInfo)
	{
		string target = Path.GetFileNameWithoutExtension(file.Name);
		string? declared = element.Attribute("name")?.Value;
		if (HasNumericMismatch(target, declared))
		{
			Logger.Warn(
				$"Nemesis Parser > Mod \"{modInfo.Name}\" > File \"{file.FullName}\" > Filename targets {target} but XML declares {declared}. Keeping filename target."
			);
		}
		return target;
	}

	public static PackFileChangeSet ParsePackFileChanges(
		IPackFile packFile,
		IModInfo modInfo,
		DirectoryInfo folder
	)
	{
		FileInfo[] editFiles = folder.GetFiles("#*.txt");

		var changeSet = new PackFileChangeSet(modInfo);
		XPathLookup lookup = new();
		foreach (FileInfo editFile in editFiles)
		{
			IEnumerable<XNode> nodes;
			XElement element;
			try
			{
				element = XElement.Load(editFile.FullName);
			}
			catch (XmlException e)
			{
				Logger.Error(
					$"Nemesis Parser > Mod \"{modInfo.Name}\" > File \"{editFile.FullName}\" > Load > FAILED > {e.Message}"
				);
				continue;
			}
			NormalizeContactEvent(element);
			string nodeName = GetTargetName(editFile, element, modInfo);

			nodes = lookup.MapFromElement(element);

			lock (packFile)
			{
				if (!packFile.PopObjectAsXml(nodeName))
				{
					packFile.Dispatcher.TrackPotentialNode(packFile, nodeName, element);
				}
			}
			MatchInsertPattern(nodeName, nodes, changeSet, lookup);
			MatchReplacePattern(nodeName, nodes, changeSet, lookup);
		}
		return changeSet;
	}

	public static PackFileChangeSet ParsePackFileChanges(
		IPackFile packFile,
		IModInfo modInfo,
		DirectoryInfo folder,
		List<XElement> remainders
	)
	{
		FileInfo[] editFiles = folder.GetFiles("#*.txt");

		var changeSet = new PackFileChangeSet(modInfo);
		XPathLookup lookup = new();
		foreach (FileInfo editFile in editFiles)
		{
			IEnumerable<XNode> nodes;
			XElement element;
			try
			{
				element = XElement.Load(editFile.FullName);
			}
			catch (XmlException e)
			{
				Logger.Error(
					$"Nemesis Parser > Mod \"{modInfo.Name}\" > File \"{editFile.FullName}\" > Load > FAILED > {e.Message}"
				);
				continue;
			}
			NormalizeContactEvent(element);
			string nodeName = GetTargetName(editFile, element, modInfo);
			
			nodes = lookup.MapFromElement(element);

			lock (packFile)
			{
				if (!packFile.PopObjectAsXml(nodeName) && !packFile.TargetExists(nodeName))
				{
					remainders.Add(element);
				}
			}
			MatchInsertPattern(nodeName, nodes, changeSet, lookup);
			MatchReplacePattern(nodeName, nodes, changeSet, lookup);
		}
		return changeSet;
	}
}
