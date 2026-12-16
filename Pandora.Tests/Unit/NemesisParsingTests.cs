// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2025 Pandora Behaviour Engine Contributors

using System.IO;
using System.Xml;
using System.Xml.Linq;
using NSubstitute;
using Pandora.API.Patch;
using Pandora.API.Patch.Skyrim64;
using Pandora.Skyrim.Format.Nemesis;
using Pandora.Skyrim.Hkx.Changes;
using XmlCake.Linq;
using XmlCake.Linq.Expressions;

namespace PandoraTests.Unit
{
	public class NemesisParsingTests
	{
		[Theory]
		[InlineData("BSRagdollContactListenerModifier", null, "contactEvent")]
		[InlineData("BSRagdollContactListenerModifier", "contactEvent", "event")]
		[InlineData("BSRagdollContactListenerModifier", "event", "event")]
		[InlineData("hkbEventDrivenModifier", null, "event")]
		public void ContactEventAlias_OnlyChangesUnambiguousDirectField(
			string type, string? other, string expected)
		{
			var root = XElement.Parse(
				"<hkobject><hkparam name='event'><hkobject><hkparam name='event'/></hkobject></hkparam></hkobject>"
			);
			root.SetAttributeValue("class", type);
			if (other != null)
				root.Add(new XElement("hkparam", new XAttribute("name", other)));
			NemesisParser.NormalizeContactEvent(root);
			NemesisParser.NormalizeContactEvent(root);
			var field = root.Element("hkparam")!;
			Assert.Equal(expected, field.Attribute("name")!.Value);
			Assert.Equal("event", field.Element("hkobject")!.Element("hkparam")!.Attribute("name")!.Value);
		}

		[Theory]
		[InlineData("#3018", "#3108", true)]
		[InlineData("#0225", "#0255", true)]
		[InlineData("#0291", "#0290", true)]
		[InlineData("#3108", "#3108", false)]
		[InlineData("#sominr$71", "#4878", false)]
		[InlineData("#4878", "#mod$71", false)]
		[InlineData("#4878", null, false)]
		public void NumericMismatch_OnlyFlagsDistinctNumericIds(string target, string? declared, bool expected)
		{
			Assert.Equal(expected, NemesisParser.HasNumericMismatch(target, declared));
		}

		[Theory]
		[InlineData("#0225", true)]
		[InlineData("#0255", false)]
		public void ReplaceAttachedParameter_RequiresDestinationPath(string root, bool expected)
		{
			var map = new XMapElement(XElement.Parse(
				"<hkobject name='#0225'><hkparam name='variableBindingSet'>null</hkparam></hkobject>"
			));
			map.MapSlice(map);
			var file = Substitute.For<IPackFile>();
			file.TryGetXMap("#0225", out Arg.Any<XMapElement?>()).Returns(call =>
			{
				call[1] = map;
				return true;
			});
			var incoming = XElement.Parse("<hkparam name='variableBindingSet'>#new</hkparam>");
			var source = new XElement("hkobject", incoming);
			var change = new ReplaceElementChange("#0225", root + "/variableBindingSet", incoming);

			Assert.Equal(expected, change.Apply(file));
			Assert.Equal(expected ? "#new" : "null", map.Lookup("#0225/variableBindingSet").Value);
			Assert.Same(source, incoming.Parent);
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditEmpty_OnlyThrowsException()
		{
			string nodeName = "#0069";
			var match = new XMatch();
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();

			Assert.ThrowsAny<Exception>(() =>
			{
				NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			});
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditElements_AddsReplaceChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement"),
				new XComment("ORIGINAL"),
				new XElement("OldElement"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<ReplaceElementChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditNoNewElements_AddsRemoveChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XComment("ORIGINAL"),
				new XElement("OldElement"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<RemoveElementChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditElementsMissingComments_NoChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement"),
				new XElement("OldElement"),
				new XComment("CLOSE"),
			]);
			var match2 = new XMatch([
				new XElement("NewElement"),
				new XComment("ORIGINAL"),
				new XElement("OldElement"),
				new XComment("CLOSE"),
			]);
			var match3 = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement"),
				new XComment("ORIGINAL"),
				new XElement("OldElement"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
			NemesisParser.ParseReplaceEdit(nodeName, match2, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
			NemesisParser.ParseReplaceEdit(nodeName, match3, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditText_AddsReplaceChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("ORIGINAL"),
				new XText("OldText"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<ReplaceTextChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditNoNewText_AddsRemoveChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XComment("ORIGINAL"),
				new XText("OldText"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<RemoveTextChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenEditTextMissingComments_NoChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XText("NewText"),
				new XText("OldText"),
				new XComment("CLOSE"),
			]);
			var match2 = new XMatch([
				new XText("NewText"),
				new XComment("ORIGINAL"),
				new XText("OldText"),
				new XComment("CLOSE"),
			]);
			var match3 = new XMatch([
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("ORIGINAL"),
				new XText("OldText"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
			NemesisParser.ParseReplaceEdit(nodeName, match2, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
			NemesisParser.ParseReplaceEdit(nodeName, match3, changeSet, lookup);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditEmpty_OnlyThrowsException()
		{
			string nodeName = "#0069";
			var match = new XMatch();
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();

			Assert.ThrowsAny<Exception>(() =>
			{
				NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			});
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditElements_AddsAppendChange()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			lookup.LookupPath(Arg.Any<XNode>()).Returns("#0069/property");
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<AppendElementChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditText_AddsInsertChange()
		{
			string nodeName = "#0069";
			var element = new XElement(
				"property",
				new XText("Some preceding text "),
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("CLOSE"),
				new XText("Some other text")
			);
			var children = element.Nodes().ToList();
			var match = new XMatch([children[1], children[2], children[3]]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<InsertTextChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditTextWithReplaceEdit_AddsInsertChange()
		{
			string nodeName = "#0069";
			var element = new XElement(
				"element",
				new XText("Some preceding text "),
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("ORIGINAL"),
				new XText("OldText"),
				new XComment("CLOSE"),
				new XText(" Some following text"),
				new XComment("OPEN"),
				new XText("Another NewText"),
				new XComment("CLOSE"),
				new XText(" Some following text")
			);
			var children = element.Nodes().ToList();
			var match = new XMatch([children[7], children[8], children[9]]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<InsertTextChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditTextNoNextSibling_AddsAppendTextChange()
		{
			string nodeName = "#0069";
			var element = new XElement(
				"property",
				new XText("Some preceding text "),
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("CLOSE")
			);
			var children = element.Nodes().ToList();
			var match = new XMatch([children[1], children[2], children[3]]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<AppendTextChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenEditTextNextSiblingIsElement_AddsAppendTextChange()
		{
			string nodeName = "#0069";
			var element = new XElement(
				"property",
				new XComment("OPEN"),
				new XText("NewText"),
				new XComment("CLOSE"),
				new XElement("sibling")
			);
			var children = element.Nodes().ToList();
			var match = new XMatch([children[0], children[1], children[2]]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received().AddChange(Arg.Any<AppendTextChange>());
		}

		[Fact]
		public void ParseInsertEdit_WhenMultipleElements_AddsMultipleAppendChanges()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement1"),
				new XElement("NewElement2"),
				new XElement("NewElement3"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			lookup.LookupPath(Arg.Any<XNode>()).Returns("#0069/property");
			NemesisParser.ParseInsertEdit(nodeName, match, changeSet, lookup);
			changeSet.Received(3).AddChange(Arg.Any<AppendElementChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenMultipleElementReplacements_AddsMultipleReplaceChanges()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XElement("NewElement1"),
				new XElement("NewElement2"),
				new XComment("ORIGINAL"),
				new XElement("OldElement1"),
				new XElement("OldElement2"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received(2).AddChange(Arg.Any<ReplaceElementChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenMultipleTextReplacements_AddsMultipleReplaceChanges()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XText("NewText1"),
				new XText("NewText2"),
				new XComment("ORIGINAL"),
				new XText("OldText1"),
				new XText("OldText2"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received(2).AddChange(Arg.Any<ReplaceTextChange>());
		}

		[Fact]
		public void ParseReplaceEdit_WhenNoNewElements_MultipleOldElements_AddsMultipleRemoveChanges()
		{
			string nodeName = "#0069";
			var match = new XMatch([
				new XComment("OPEN"),
				new XComment("ORIGINAL"),
				new XElement("OldElement1"),
				new XElement("OldElement2"),
				new XElement("OldElement3"),
				new XComment("CLOSE"),
			]);
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			NemesisParser.ParseReplaceEdit(nodeName, match, changeSet, lookup);
			changeSet.Received(3).AddChange(Arg.Any<RemoveElementChange>());
		}

		[Fact]
		public void MatchReplacePattern_WhenNoMatches_ReturnsFalse()
		{
			string nodeName = "#0069";
			var nodes = new List<XNode> { new XElement("plain"), new XText("nothing special") };
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			var lookup = Substitute.For<IXPathLookup>();
			bool result = NemesisParser.MatchReplacePattern(nodeName, nodes, changeSet, lookup);
			Assert.False(result);
			changeSet.DidNotReceive().AddChange(Arg.Any<IPackFileChange>());
		}

		[Fact]
		public void MatchInsertPattern_WhenNoMatches_ReturnsFalse()
		{
			string nodeName = "#0069";
			var nodes = new List<XNode> { new XElement("plain"), new XText("nothing special") };
			var modInfo = Substitute.For<IModInfo>();
			var changeSet = new PackFileChangeSet(modInfo);
			var lookup = Substitute.For<IXPathLookup>();
			bool result = NemesisParser.MatchInsertPattern(nodeName, nodes, changeSet, lookup);
			Assert.False(result);
		}

		[Fact]
		public void MatchReplacePattern_WhenSameTokenReplacedTwiceInOneText_BothApply()
		{
			// Staff Blocking blockbehavior #0226: #0231 is replaced at its first and third occurrence only.
			var edit = XElement.Parse(
				"""
				<hkobject name="#0226">
					<hkparam name="generators" numelements="5">
				<!-- MOD_CODE ~test~ OPEN -->
						#test$2
				<!-- ORIGINAL -->
						#0231
				<!-- CLOSE -->
						#0239
						#0231
				<!-- MOD_CODE ~test~ OPEN -->
						#test$2
				<!-- ORIGINAL -->
						#0231
				<!-- CLOSE -->
						#0227
					</hkparam>
				</hkobject>
				"""
			);
			var lookup = new XPathLookup();
			var changes = new List<IPackFileChange>();
			IPackFileChangeOwner changeSet = Substitute.For<IPackFileChangeOwner>();
			changeSet
				.When(c => c.AddChange(Arg.Any<IPackFileChange>()))
				.Do(c => changes.Add(c.Arg<IPackFileChange>()));
			NemesisParser.MatchReplacePattern("#0226", lookup.MapFromElement(edit), changeSet, lookup);

			// the parsed paths start at the node name, so the node sits under a root
			XMapElement mapElement = new(
				new XElement(
					"root",
					new XElement(
						"hkobject",
						new XAttribute("name", "#0226"),
						new XElement(
							"hkparam",
							new XAttribute("name", "generators"),
							new XAttribute("numelements", "5"),
							new XText("#0231 #0239 #0231 #0231 #0227")
						)
					)
				)
			);
			mapElement.MapAll();
			var packFile = Substitute.For<IPackFile>();
			packFile
				.TryGetXMap(Arg.Any<string>(), out Arg.Any<XMapElement?>())
				.Returns(s =>
				{
					s[1] = mapElement;
					return true;
				});

			Assert.Equal(2, changes.Count);
			Assert.All(changes, change => Assert.True(change.Apply(packFile)));
			Assert.Equal(
				"#test$2 #0239 #0231 #test$2 #0227",
				mapElement.NavigateTo("#0226/generators").Value
			);
		}

		[Fact]
		public void ParsePackFileChanges_UsesFileNameWhenObjectNameDiffers()
		{
			var directory = Directory.CreateDirectory(
				Path.Combine(Path.GetTempPath(), "pandora-node-id-" + Guid.NewGuid().ToString("N"))
			);
			try
			{
				File.WriteAllText(
					Path.Combine(directory.FullName, "#sominr$71.txt"),
					"""
					<hkobject name="#4878" class="hkbModifierGenerator" signature="0x1f81fae6">
						<hkparam name="generator">#0094</hkparam>
					</hkobject>
					"""
				);

				var packFile = Substitute.For<IPackFile>();
				var dispatcher = Substitute.For<IPackFileDispatcher>();
				packFile.Dispatcher.Returns(dispatcher);
				packFile.PopObjectAsXml(Arg.Any<string>()).Returns(false);
				var mod = Substitute.For<IModInfo>();
				mod.Name.Returns("sominr");

				NemesisParser.ParsePackFileChanges(packFile, mod, directory);

				dispatcher
					.Received(1)
					.TrackPotentialNode(packFile, "#sominr$71", Arg.Any<XElement>());
				dispatcher
					.DidNotReceive()
					.TrackPotentialNode(packFile, "#4878", Arg.Any<XElement>());
			}
			finally
			{
				directory.Delete(true);
			}
		}
	}
}
