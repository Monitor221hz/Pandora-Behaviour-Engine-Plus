// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2023-2026 Pandora Behaviour Engine Contributors

using System;
using System.Collections.Generic;
using System.IO;
using NLog;
using Pandora.API.Patch.Skyrim64;
using Pandora.API.Patch.Skyrim64.AnimSetData;
using Pandora.Core.Extensions;
using Pandora.Core.Paths;
using Pandora.Core.Paths.Abstractions;
using Pandora.Core.Paths.Extensions;

namespace Pandora.Skyrim.AnimSetData;

public class AnimSetDataManager : IAnimSetDataManager
{
	private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

	private const string ANIMSETDATA_FILENAME = "animationsetdatasinglefile.txt";
	private const string VANILLA_HKXPATHS_FILENAME = "vanilla_hkxpaths.txt";

	private readonly IEnginePathsFacade _pathContext;

	public FileInfo TemplateAnimSetDataSingleFile { get; }
	public FileInfo OutputAnimSetDataSingleFile => throw new NotImplementedException();

	private readonly FileInfo _vanillaHkxFiles;

	private HashSet<string> _vanillaAnimationPaths = new HashSet<string>(
		StringComparer.OrdinalIgnoreCase
	);

	private readonly IList<string> _projectPaths = [];
	internal IList<IProjectAnimSetData> AnimSetDataList { get; set; } = [];
	internal Dictionary<string, IProjectAnimSetData> AnimSetDataMap { get; private set; } =
		new(StringComparer.OrdinalIgnoreCase);

	public AnimSetDataManager(IEnginePathsFacade pathContext)
	{
		_pathContext = pathContext;

		_vanillaHkxFiles = new FileInfo(
			Path.Join(pathContext.TemplateFolder.FullName, VANILLA_HKXPATHS_FILENAME)
		);
		TemplateAnimSetDataSingleFile = new(
			Path.Join(_pathContext.TemplateFolder.FullName, ANIMSETDATA_FILENAME)
		);
	}

	public bool SplitAnimSetDataSingleFile(IProjectManager projectManager)
	{
		try
		{
			using (var readStream = TemplateAnimSetDataSingleFile.OpenRead())
			{
				using (var reader = new StreamReader(readStream))
				{
					int numProjects = int.Parse(reader.ReadLine()!);
					for (int i = 0; i < numProjects; i++)
					{
						_projectPaths.Add(reader.ReadLineOrEmpty());
					}

					for (int i = 0; i < numProjects; i++)
					{
						if (!ProjectAnimSetData.TryRead(reader, out var animSetData))
						{
							return false;
						}
						AnimSetDataList.Add(animSetData);

						IProject? activeProject = null;
						var projectName = GamePath.GetFileNameWithoutExtension(_projectPaths[i]);
						if (projectManager.ProjectLoaded(projectName))
						{
							activeProject = projectManager.LookupProject(projectName);
							activeProject.AnimSetData = animSetData;
						}

						AnimSetDataMap[projectName] = animSetData;

						//#if DEBUG
						//						FileInfo animDataFile = new FileInfo($"{outputFolder.FullName}\\animsetdata\\{(Path.GetFileName(projectPaths[i]))}");
						//						if (animDataFile.Exists) { animDataFile.Delete(); }
						//						if (!(animDataFile.Directory!.Exists)) { animDataFile.Directory.Create(); }
						//						using (var stream = animDataFile.OpenWrite())
						//						{
						//							using (var writer = new StreamWriter(stream))
						//							{
						//								writer.Write(animSetDataList[i]);
						//							}
						//						}

						//#endif
					}
				}
			}
			Logger.Info("Successfully split TemplateAnimSetData into individual entries.");
			return true;
		}
		catch (FormatException ex)
		{
			Logger.Error(ex, $"Invalid format while reading {TemplateAnimSetDataSingleFile.Name}");
			return false;
		}
		catch (IOException ex)
		{
			Logger.Error(ex, $"I/O error while processing {TemplateAnimSetDataSingleFile.Name}");
			return false;
		}
		catch (Exception ex)
		{
			Logger.Fatal(
				ex,
				$"Unexpected error while splitting TemplateAnimSetData from {TemplateAnimSetDataSingleFile.Name}"
			);
			throw;
		}
	}

	internal void AddProject(string projectPath, ProjectAnimSetData animSetData)
	{
		_projectPaths.Add(projectPath);
		AnimSetDataList.Add(animSetData);
		AnimSetDataMap[GamePath.GetFileNameWithoutExtension(projectPath)] = animSetData;
	}

	internal void ReorderProjects(
		IReadOnlyList<string> projectPaths,
		IReadOnlyCollection<string>? removedProjects = null
	)
	{
		var removed = new HashSet<string>(removedProjects ?? [], StringComparer.OrdinalIgnoreCase);
		var pending = new Dictionary<string, Queue<IProjectAnimSetData>>(
			StringComparer.OrdinalIgnoreCase
		);
		for (int i = 0; i < _projectPaths.Count; i++)
		{
			string key = GamePath.GetFileNameWithoutExtension(_projectPaths[i]);
			if (!pending.TryGetValue(key, out Queue<IProjectAnimSetData>? queue))
			{
				queue = new Queue<IProjectAnimSetData>();
				pending[key] = queue;
			}
			queue.Enqueue(AnimSetDataList[i]);
		}

		var previousPaths = _projectPaths.ToList();
		_projectPaths.Clear();
		AnimSetDataList.Clear();
		AnimSetDataMap = [];
		foreach (string projectPath in projectPaths)
		{
			string key = GamePath.GetFileNameWithoutExtension(projectPath);
			if (
				!pending.TryGetValue(key, out Queue<IProjectAnimSetData>? queue)
				|| queue.Count == 0
			)
			{
				throw new InvalidDataException(
					$"Animation set project list names {key}, which is not loaded."
				);
			}
			IProjectAnimSetData project = queue.Dequeue();
			_projectPaths.Add(projectPath);
			AnimSetDataList.Add(project);
			AnimSetDataMap[key] = project;
		}

		foreach (string previousPath in previousPaths)
		{
			string key = Path.GetFileNameWithoutExtension(previousPath);
			if (
				!pending.TryGetValue(key, out Queue<IProjectAnimSetData>? queue)
				|| queue.Count == 0
			)
			{
				continue;
			}

			IProjectAnimSetData project = queue.Dequeue();
			if (removed.Contains(key))
			{
				continue;
			}

			_projectPaths.Add(previousPath);
			AnimSetDataList.Add(project);
			AnimSetDataMap[key] = project;
		}
	}

	public void MergeAnimSetDataSingleFile()
	{
		try
		{
			var outputAnimSetDataSingleFile = _pathContext.OutputMeshesFolder.ResolveOutputFile(
				ANIMSETDATA_FILENAME,
				_pathContext.GameDataFolder.ResolveDirectory(_pathContext.OutputMeshesFolder.Name)
			);
			if (
				outputAnimSetDataSingleFile.Directory != null
				&& !outputAnimSetDataSingleFile.Directory.Exists
			)
			{
				outputAnimSetDataSingleFile.Directory.Create();
				Logger.Debug($"Created directory for OutputAnimSetData output");
			}

			using (var writeStream = outputAnimSetDataSingleFile.Create())
			using (var writer = new StreamWriter(writeStream))
			{
				writer.NewLine = StringBuilderExtensions.Crlf;
				writer.WriteLine(_projectPaths.Count);
				Logger.Info($"Merging {_projectPaths.Count} projects into OutputAnimSetData file");

				foreach (var projectPath in _projectPaths)
				{
					writer.WriteLine(projectPath);
				}

				foreach (ProjectAnimSetData animSetData in AnimSetDataList)
				{
					writer.Write(animSetData);
				}
			}

			Logger.Info($"Successfully merged OutputAnimSetData file");
		}
		catch (IOException ex)
		{
			Logger.Error(ex, $"I/O error while writing OutputAnimSetData file");
		}
		catch (Exception ex)
		{
			Logger.Fatal(ex, $"Unexpected error while merging AnimSetData file");
			throw;
		}
	}
}
