// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

using NSubstitute;
using Pandora.API.Patch;
using Pandora.API.Patch.Skyrim64;
using Pandora.API.Patch.Skyrim64.AnimSetData;
using Pandora.Core.Paths.Abstractions;
using Pandora.Models.Patch.Skyrim64.Format.Nemesis;
using Pandora.Skyrim.AnimData;
using Pandora.Skyrim.AnimSetData;

namespace PandoraTests.Unit;

public class NemesisCachePatchTests : IDisposable
{
	private readonly DirectoryInfo _output;

	public NemesisCachePatchTests()
	{
		_output = new DirectoryInfo(
			Path.Combine(Path.GetTempPath(), $"PandoraNemesis_{Guid.NewGuid():N}")
		);
		_output.Create();
	}

	public void Dispose()
	{
		if (_output.Exists)
		{
			_output.Delete(true);
		}
	}

	[Fact]
	public void LaterModCacheIndexesStartAfterEarlierAnimations()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);

		string first = ModFolder("aaaaaa", "DefaultMale", ["AlphaClip"], ["1", "0", "0", "0"]);
		string second = ModFolder("bbbbbb", "DefaultMale", ["BetaClip"], ["1", "0", "0", "0"]);

		var patcher = new NemesisCachePatcher();
		patcher.Apply(Mod("aaaaaa", 0, first), anim, sets, projects);
		patcher.Apply(Mod("bbbbbb", 1, second), anim, sets, projects);

		ProjectAnimData male = anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!;
		Assert.Contains(male.GetClipIDs(), id => id == "32767");
		Assert.Contains(male.GetClipIDs(), id => id == "32766");
		Assert.Equal("32767", male.BoundMotionDataProject!.Blocks[^2].ClipID);
		Assert.Equal("32766", male.BoundMotionDataProject.Blocks[^1].ClipID);
	}

	[Fact]
	public void LowestTokenIsTheModBase()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);

		ProjectAnimData male = anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!;
		int firstId = male.MaxNumericClipId() + 1;
		string startsAtOne = MotionOnlyMod("aaaaaa", "DefaultMale", 1);
		string startsAtZero = MotionOnlyMod("bbbbbb", "DefaultMale", 0);

		var patcher = new NemesisCachePatcher();
		patcher.Apply(Mod("aaaaaa", 0, startsAtOne), anim, sets, projects);
		patcher.Apply(Mod("bbbbbb", 1, startsAtZero), anim, sets, projects);

		Assert.Contains(
			male.BoundMotionDataProject!.Blocks,
			block => block.ClipID == firstId.ToString()
		);
		Assert.Contains(
			male.BoundMotionDataProject.Blocks,
			block => block.ClipID == (firstId + 1).ToString()
		);
	}

	[Fact]
	public void GappedTokensAreReindexedBeforeTheNextMod()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);

		ProjectAnimData male = anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!;
		int firstId = male.MaxNumericClipId() + 1;
		string gapped = MotionTokens("aaaaaa", "DefaultMale", 1, 3);
		string following = MotionOnlyMod("bbbbbb", "DefaultMale", 0);

		var patcher = new NemesisCachePatcher();
		patcher.Apply(Mod("aaaaaa", 0, gapped), anim, sets, projects);
		patcher.Apply(Mod("bbbbbb", 1, following), anim, sets, projects);

		Assert.Contains(
			male.BoundMotionDataProject!.Blocks,
			block => block.ClipID == firstId.ToString()
		);
		Assert.Contains(
			male.BoundMotionDataProject.Blocks,
			block => block.ClipID == (firstId + 1).ToString()
		);
		Assert.Contains(
			male.BoundMotionDataProject.Blocks,
			block => block.ClipID == (firstId + 2).ToString()
		);
	}

	[Fact]
	public void DeclaredEventCountWithoutEventLinesDoesNotReadPastTheFile()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);

		ProjectAnimData male = anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!;
		int before = male.GetLineCount();
		string root = Path.Combine(_output.FullName, "oldclip");
		string folder = Path.Combine(root, "animationdatasinglefile", "DefaultMale");
		Directory.CreateDirectory(folder);
		File.WriteAllLines(
			Path.Combine(folder, "PowerClip~oldclip$0.txt"),
			["PowerClip", "oldclip$0", "1", "0", "0", "7", "Hit:0.2"]
		);

		new NemesisCachePatcher().Apply(Mod("oldclip", 0, root), anim, sets, projects);

		Assert.Equal(before + 8, male.GetLineCount());
		Assert.Contains("Hit:0.2", male.ToString());
	}

	[Fact]
	public void AnimationNamesWithoutCacheDataDoNotShiftLaterTokens()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);

		string first = ModFolder("aaaaaa", "DefaultMale", ["AlphaClip"], ["1", "0", "0", "0"]);
		Directory.CreateDirectory(Path.Combine(first, "defaultmale"));
		File.WriteAllLines(
			Path.Combine(first, "defaultmale", "#0029.txt"),
			[
				"<hkparam name=\"animationNames\" numelements=\"1656\">",
				"<!-- MOD_CODE ~aaaaaa~ OPEN -->",
				"<hkcstring>Animations\\Alpha.hkx</hkcstring>",
				"<hkcstring>Animations\\NoCache.hkx</hkcstring>",
				"<!-- CLOSE -->",
				"</hkparam>",
			]
		);
		string second = ModFolder("bbbbbb", "DefaultMale", ["BetaClip"], ["1", "0", "0", "0"]);

		var patcher = new NemesisCachePatcher();
		patcher.Apply(Mod("aaaaaa", 0, first), anim, sets, projects);
		patcher.Apply(Mod("bbbbbb", 1, second), anim, sets, projects);

		ProjectAnimData male = anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!;
		Assert.Contains(male.GetClipIDs(), id => id == "32767");
		Assert.Contains(male.GetClipIDs(), id => id == "32766");
	}

	[Fact]
	public void MotionSampleCountFollowsLinesAddedOrRemoved()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		sets.SplitAnimSetDataSingleFile(projects);

		string root = Path.Combine(_output.FullName, "motcnt");
		string folder = Path.Combine(root, "animationdatasinglefile", "DefaultMale");
		Directory.CreateDirectory(folder);
		File.WriteAllLines(
			Path.Combine(folder, "90001.txt"),
			[
				"90001",
				"1.7",
				"8",
				"<!-- MOD_CODE ~motcnt~ OPEN -->",
				"0.4 0 0 0",
				"0.6 0 1 0",
				"//* delete this line *//",
				"1.0 0 1 0",
				"//* delete this line *//",
				"//* delete this line *//",
				"1.4 0 2 0",
				"//* delete this line *//",
				"<!-- ORIGINAL -->",
				"0.3 0 0 0",
				"0.5 0 0 0",
				"0.8 0 0 0",
				"1.0 0 0 0",
				"1.1 0 0 0",
				"1.3 0 0 0",
				"1.4 0 0 0",
				"1.7 0 0 0",
				"<!-- CLOSE -->",
				"1",
				"1.7 0 0 0 1",
			]
		);
		File.WriteAllLines(
			Path.Combine(folder, "90002.txt"),
			[
				"90002",
				"1",
				"2",
				"0.1 0 0 0",
				"0.2 0 0 0",
				"<!-- MOD_CODE ~motcnt~ OPEN -->",
				"0.3 0 5 0",
				"<!-- CLOSE -->",
				"1",
				"1 0 0 0 1",
			]
		);
		File.WriteAllLines(
			Path.Combine(folder, "90003.txt"),
			[
				"90003",
				"1.5",
				"<!-- MOD_CODE ~motcnt~ OPEN -->",
				"4",
				"0.33 0 70 0",
				"0.56 0 150 0",
				"0.83 0 150 0",
				"1.16 0 190 0",
				"<!-- ORIGINAL -->",
				"1",
				"1.5 0 0 0",
				"<!-- CLOSE -->",
				"1",
				"1.5 0 0 0 1",
			]
		);

		new NemesisCachePatcher().Apply(Mod("motcnt", 0, root), anim, sets, projects);

		MotionData motion = (MotionData)
			anim.AnimDataAt(anim.IndexOfProject("DefaultMale"))!.BoundMotionDataProject!;
		var shorter = motion.Blocks.Last(block => block.ClipID == "90001");
		var longer = motion.Blocks.Last(block => block.ClipID == "90002");
		var replaced = motion.Blocks.Last(block => block.ClipID == "90003");
		Assert.Equal(4, shorter.NumTranslations);
		Assert.Equal(3, longer.NumTranslations);
		Assert.Equal(4, replaced.NumTranslations);
		Assert.Equal("4", shorter.ToString().Split('\n')[2].Trim());
		Assert.Equal("3", longer.ToString().Split('\n')[2].Trim());
		Assert.Equal("4", replaced.ToString().Split('\n')[2].Trim());
	}

	[Fact]
	public void CompanionSetFileThatNamesAnotherSetDoesNotAbort()
	{
		string template = Template("animationsetdatasinglefile.txt");
		var anim = LoadAnimData(Template("animationdatasinglefile.txt"));
		var projects = Substitute.For<IProjectManager>();
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		Assert.True(sets.SplitAnimSetDataSingleFile(projects));
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);

		IProjectAnimSetData horse = sets.AnimSetDataMap["HorseProject"];
		int before = horse.AnimSetsByName["FullCharacter.txt"].AnimInfos.Count;
		string root = Path.Combine(_output.FullName, "hpmhr");
		string folder = Path.Combine(
			root,
			"animationsetdatasinglefile",
			"HorseProjectData~HorseProject"
		);
		Directory.CreateDirectory(folder);
		File.WriteAllLines(
			Path.Combine(folder, "horseproject.txt"),
			[
				"FullCharacter.txt",
				"<!-- MOD_CODE ~hpmhr~ OPEN -->",
				"2682081315",
				"3020992181",
				"7891816",
				"<!-- CLOSE -->",
			]
		);
		var setLines = new List<string> { "V3", "0", "0", "0", before.ToString() };
		for (int i = 0; i < before; i++)
		{
			setLines.Add("1");
			setLines.Add("2");
			setLines.Add("7891816");
		}

		setLines.Add("<!-- MOD_CODE ~hpmhr~ OPEN -->");
		setLines.Add("2682081315");
		setLines.Add("3020992181");
		setLines.Add("7891816");
		setLines.Add("<!-- CLOSE -->");
		File.WriteAllLines(Path.Combine(folder, "fullcharacter.txt"), setLines);

		new NemesisCachePatcher().Apply(Mod("hpmhr", 0, root), anim, sets, projects);

		Assert.False(horse.AnimSetsByName.ContainsKey("horseproject.txt"));
		Assert.Equal(before + 1, horse.AnimSetsByName["FullCharacter.txt"].AnimInfos.Count);
	}

	[Fact]
	public void LaterModHeaderKeepsEarlierNewProjects()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		Assert.True(sets.SplitAnimSetDataSingleFile(projects));

		string first = NewCreatureMod("crabbb", "ADLTestMudcrabProject");
		string second = NewCreatureMod("skeevv", "ADLTestSkeeverProject");

		var patcher = new NemesisCachePatcher();
		patcher.Apply(Mod("crabbb", 0, first), anim, sets, projects);
		patcher.Apply(Mod("skeevv", 1, second), anim, sets, projects);

		Assert.True(anim.IndexOfProject("ADLTestMudcrabProject") >= 0);
		Assert.True(anim.IndexOfProject("ADLTestSkeeverProject") >= 0);
		Assert.True(sets.AnimSetDataMap.ContainsKey("ADLTestMudcrabProject"));
		Assert.True(sets.AnimSetDataMap.ContainsKey("ADLTestSkeeverProject"));
	}

	[Fact]
	public void HeaderDeletionStillRemovesTheNamedProject()
	{
		string template = Template("animationdatasinglefile.txt");
		var anim = LoadAnimData(template);
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		Assert.True(sets.SplitAnimSetDataSingleFile(projects));

		string root = Path.Combine(_output.FullName, "delprj");
		string animHeader = Path.Combine(root, "animationdatasinglefile", "$header$");
		Directory.CreateDirectory(animHeader);
		var animLines = new List<string>();
		foreach (string name in ProjectNames(template))
		{
			if (name.Equals("HareProject.txt", StringComparison.OrdinalIgnoreCase))
			{
				animLines.Add("<!-- MOD_CODE ~delprj~ OPEN -->");
				animLines.Add("//* delete this line *//");
				animLines.Add("<!-- ORIGINAL -->");
				animLines.Add(name);
				animLines.Add("<!-- CLOSE -->");
				continue;
			}

			animLines.Add(name);
		}

		File.WriteAllLines(Path.Combine(animHeader, "$header$.txt"), animLines);

		string setTemplate = Template("animationsetdatasinglefile.txt");
		string setHeader = Path.Combine(root, "animationsetdatasinglefile", "$header$");
		Directory.CreateDirectory(setHeader);
		var setLines = new List<string>();
		foreach (string name in ProjectNames(setTemplate))
		{
			if (name.Equals("HareProjectData\\HareProject.txt", StringComparison.OrdinalIgnoreCase))
			{
				setLines.Add("<!-- MOD_CODE ~delprj~ OPEN -->");
				setLines.Add("//* delete this line *//");
				setLines.Add("<!-- ORIGINAL -->");
				setLines.Add(name);
				setLines.Add("<!-- CLOSE -->");
				continue;
			}

			setLines.Add(name);
		}

		File.WriteAllLines(Path.Combine(setHeader, "$header$.txt"), setLines);

		new NemesisCachePatcher().Apply(Mod("delprj", 0, root), anim, sets, projects);

		Assert.True(anim.IndexOfProject("HareProject") < 0);
		Assert.True(anim.IndexOfProject("ChickenProject") >= 0);
		Assert.False(sets.AnimSetDataMap.ContainsKey("HareProject"));
		Assert.True(sets.AnimSetDataMap.ContainsKey("ChickenProject"));
	}

	[Fact]
	public void DummyCachePatchesAppearInMergedFiles()
	{
		string templateDir = Resources.TemplateDirectory.FullName;
		IEnginePathsFacade paths = Paths(templateDir, _output.FullName);
		var anim = new AnimDataManager(paths);
		var unloaded = Substitute.For<IProjectManager>();
		unloaded.ProjectLoaded(Arg.Any<string>()).Returns(false);
		anim.SplitAnimDataSingleFile(unloaded);
		var sets = new AnimSetDataManager(paths);
		Assert.True(sets.SplitAnimSetDataSingleFile(unloaded));
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);

		string root = ModFolder("dummyy", "DefaultMale", ["DummyClip"], ["1", "0", "0", "0"]);
		IProjectAnimSetData horse = sets.AnimSetDataMap["HorseProject"];
		int before = horse.AnimSetsByName["FullCharacter.txt"].AnimInfos.Count;
		string folder = Path.Combine(
			root,
			"animationsetdatasinglefile",
			"HorseProjectData~HorseProject"
		);
		Directory.CreateDirectory(folder);
		var setLines = new List<string> { "V3", "0", "0", "0", before.ToString() };
		for (int i = 0; i < before; i++)
		{
			setLines.Add("1");
			setLines.Add("2");
			setLines.Add("7891816");
		}

		setLines.Add("<!-- MOD_CODE ~dummyy~ OPEN -->");
		setLines.Add("111000111");
		setLines.Add("222000222");
		setLines.Add("7891816");
		setLines.Add("<!-- CLOSE -->");
		File.WriteAllLines(Path.Combine(folder, "fullcharacter.txt"), setLines);

		new NemesisCachePatcher().Apply(Mod("dummyy", 0, root), anim, sets, projects);
		anim.MergeAnimDataSingleFile();
		sets.MergeAnimSetDataSingleFile();

		string animText = File.ReadAllText(
			Path.Combine(_output.FullName, "animationdatasinglefile.txt")
		);
		string setText = File.ReadAllText(
			Path.Combine(_output.FullName, "animationsetdatasinglefile.txt")
		);
		Assert.Contains("DummyClip", animText);
		Assert.Contains("111000111", setText);
		Assert.Contains("222000222", setText);
		Assert.Equal(before + 1, horse.AnimSetsByName["FullCharacter.txt"].AnimInfos.Count);
	}

	[Fact]
	public void ProjectListPathsMatchLoadedProjects()
	{
		var (anim, sets, projects) = LoadTemplates();
		IProjectAnimSetData horse = sets.AnimSetDataMap["HorseProject"];
		string root = Path.Combine(_output.FullName, "listed");
		string header = Path.Combine(root, "animationsetdatasinglefile", "$header$");
		Directory.CreateDirectory(header);
		File.WriteAllLines(
			Path.Combine(header, "$header$.txt"),
			[@"HorseProjectData\HorseProject.txt", @"ChickenProjectData\ChickenProject.txt"]
		);

		new NemesisCachePatcher().Apply(Mod("listed", 0, root), anim, sets, projects);

		Assert.Equal(["HorseProject", "ChickenProject"], sets.AnimSetDataMap.Keys);
		Assert.Same(horse, sets.AnimSetDataMap["HorseProject"]);
	}

	[Fact]
	public void NewSetProjectFilesAreFoundIgnoringCase()
	{
		var (anim, sets, projects) = LoadTemplates();
		string root = Path.Combine(_output.FullName, "casing");
		string cache = Path.Combine(root, "AnimationSetDataSingleFile");
		string header = Path.Combine(cache, "$Header$");
		string folder = Path.Combine(cache, "newprojectdata~newproject");
		Directory.CreateDirectory(header);
		Directory.CreateDirectory(folder);
		File.WriteAllLines(
			Path.Combine(header, "$Header$.txt"),
			[@"NewProjectData\NewProject.txt"]
		);
		File.WriteAllLines(Path.Combine(folder, "$Header$.txt"), ["1", "FullCharacter.txt"]);
		File.WriteAllLines(
			Path.Combine(folder, "fullcharacter.txt"),
			["V3", "0", "0", "0", "1", "1", "2", "7891816"]
		);

		new NemesisCachePatcher().Apply(Mod("casing", 0, root), anim, sets, projects);

		IProjectAnimSetData added = sets.AnimSetDataMap["NewProject"];
		Assert.Single(added.AnimSetsByName["FullCharacter.txt"].AnimInfos);
	}

	private (AnimDataManager, AnimSetDataManager, IProjectManager) LoadTemplates()
	{
		string template = Template("animationsetdatasinglefile.txt");
		var projects = Substitute.For<IProjectManager>();
		projects.TryGetProject(Arg.Any<string>(), out Arg.Any<IProject?>()).Returns(false);
		projects.ActivePackFiles.Returns([]);
		var sets = new AnimSetDataManager(Paths(Path.GetDirectoryName(template)!));
		Assert.True(sets.SplitAnimSetDataSingleFile(projects));
		return (LoadAnimData(Template("animationdatasinglefile.txt")), sets, projects);
	}

	private AnimDataManager LoadAnimData(string templatePath, string? outputFolder = null)
	{
		var manager = new AnimDataManager(
			Paths(Path.GetDirectoryName(templatePath)!, outputFolder)
		);
		var projects = Substitute.For<IProjectManager>();
		projects.ProjectLoaded(Arg.Any<string>()).Returns(false);
		manager.SplitAnimDataSingleFile(projects);
		return manager;
	}

	private IEnginePathsFacade Paths(string templateFolder, string? outputFolder = null)
	{
		var paths = Substitute.For<IEnginePathsFacade>();
		paths.TemplateFolder.Returns(new DirectoryInfo(templateFolder));
		paths.OutputMeshesFolder.Returns(new DirectoryInfo(outputFolder ?? _output.FullName));
		paths.GameDataFolder.Returns(_output);
		return paths;
	}

	private string MotionTokens(string modcode, string project, params int[] tokens)
	{
		string root = Path.Combine(_output.FullName, modcode);
		string folder = Path.Combine(root, "animationdatasinglefile", project);
		Directory.CreateDirectory(folder);
		foreach (int token in tokens)
		{
			string code = $"{modcode}${token}";
			File.WriteAllLines(
				Path.Combine(folder, $"{code}.txt"),
				[code, "1", "1", "1 0 0 0", "1", "1 0 0 0 1", ""]
			);
		}

		return root;
	}

	private string MotionOnlyMod(string modcode, string project, int token)
	{
		string root = Path.Combine(_output.FullName, modcode);
		string folder = Path.Combine(root, "animationdatasinglefile", project);
		Directory.CreateDirectory(folder);
		string code = $"{modcode}${token}";
		File.WriteAllLines(
			Path.Combine(folder, $"{code}.txt"),
			[code, "1", "1", "1 0 0 0", "1", "1 0 0 0 1", ""]
		);
		return root;
	}

	private string NewCreatureMod(string modcode, string project)
	{
		string root = Path.Combine(_output.FullName, modcode);
		string animRoot = Path.Combine(root, "animationdatasinglefile");
		string animHeader = Path.Combine(animRoot, "$header$");
		string animFolder = Path.Combine(animRoot, project);
		Directory.CreateDirectory(animHeader);
		Directory.CreateDirectory(animFolder);

		var animLines = ProjectNames(Template("animationdatasinglefile.txt"));
		animLines.Add($"<!-- MOD_CODE ~{modcode}~ OPEN -->");
		animLines.Add($"{project}.txt");
		animLines.Add("<!-- CLOSE -->");
		File.WriteAllLines(Path.Combine(animHeader, "$header$.txt"), animLines);
		File.WriteAllLines(Path.Combine(animFolder, "$header$.txt"), ["4", "1", "0", "1"]);
		File.WriteAllLines(
			Path.Combine(animFolder, "Idle.txt"),
			["Idle", "0", "1", "0", "0", "0", ""]
		);
		File.WriteAllLines(
			Path.Combine(animFolder, "0.txt"),
			["0", "1", "1", "1 0 0 0", "1", "1 0 0 0 1", ""]
		);
		File.WriteAllLines(Path.Combine(animFolder, "$order$.txt"), ["Idle.txt", "0.txt"]);

		string setRoot = Path.Combine(root, "animationsetdatasinglefile");
		string setHeader = Path.Combine(setRoot, "$header$");
		string setFolder = Path.Combine(setRoot, $"{project}Data~{project}");
		Directory.CreateDirectory(setHeader);
		Directory.CreateDirectory(setFolder);
		var setLines = ProjectNames(Template("animationsetdatasinglefile.txt"));
		setLines.Add($"<!-- MOD_CODE ~{modcode}~ OPEN -->");
		setLines.Add($"{project}Data\\{project}.txt");
		setLines.Add("<!-- CLOSE -->");
		File.WriteAllLines(Path.Combine(setHeader, "$header$.txt"), setLines);
		File.WriteAllLines(Path.Combine(setFolder, "$header$.txt"), ["1", "FullCharacter.txt"]);
		File.WriteAllLines(
			Path.Combine(setFolder, $"{modcode}$FullCharacter.txt"),
			["V3", "0", "0", "0", "0"]
		);
		return root;
	}

	private static List<string> ProjectNames(string cachePath)
	{
		string[] lines = File.ReadAllLines(cachePath);
		int count = int.Parse(lines[0]);
		return lines.Skip(1).Take(count).ToList();
	}

	private string ModFolder(
		string modcode,
		string project,
		string[] clipNames,
		string[] fixedFields
	)
	{
		string root = Path.Combine(_output.FullName, modcode);
		string folder = Path.Combine(root, "animationdatasinglefile", project);
		Directory.CreateDirectory(folder);
		for (int i = 0; i < clipNames.Length; i++)
		{
			string code = $"{modcode}${i}";
			File.WriteAllLines(
				Path.Combine(folder, $"{clipNames[i]}~{code}.txt"),
				[clipNames[i], code, fixedFields[0], fixedFields[1], fixedFields[2], "0", ""]
			);
			File.WriteAllLines(
				Path.Combine(folder, $"{code}.txt"),
				[code, "1", "1", "1 0 0 0", "1", "1 0 0 0 1", ""]
			);
		}

		return root;
	}

	private static IModInfo Mod(string code, uint priority, string folder)
	{
		var mod = Substitute.For<IModInfo>();
		mod.Code.Returns(code);
		mod.Priority.Returns(priority);
		mod.Format.Returns(IModInfo.ModFormat.Nemesis);
		mod.Folder.Returns(new DirectoryInfo(folder));
		return mod;
	}

	private static string Template(string fileName) =>
		Path.Combine(Resources.TemplateDirectory.FullName, fileName);
}
