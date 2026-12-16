using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class TestSuites
{
    public static TestSuiteRegistry Create(TestRunOptions options)
    {
        var assets=options.Assets;var previews=options.Previews;var speechFile=options.SpeechFile;
        string RequiredAssets()=>assets??throw new ArgumentException("This suite requires --assets PATH.");
        var registry=new TestSuiteRegistry();
        registry.Add("FishingSessionTests.RunAsync",FishingSessionTests.RunAsync);
        registry.Add("FishingRecoveryTests.RunAsync",FishingRecoveryTests.RunAsync);
        registry.Add("FishingPresentationTests.Run",()=>Task.FromResult(FishingPresentationTests.Run(RequiredAssets(),previews)),requiresAssets:true);
        registry.Add("DesktopEffectEmissionTests.Run",()=>Task.FromResult(DesktopEffectEmissionTests.Run()));
        registry.Add("DesktopLightClockTests.Run",()=>Task.FromResult(DesktopLightClockTests.Run(RequiredAssets(),previews)));
        registry.Add("DesktopSceneryBlendTests.Run",()=>Task.FromResult(DesktopSceneryBlendTests.Run(RequiredAssets(),previews)));
        registry.Add("ForegroundSheetTests.Run",()=>Task.FromResult(ForegroundSheetTests.Run(RequiredAssets(),previews)));
        registry.Add("DesktopGlowMaskTests.Run",()=>Task.FromResult(DesktopGlowMaskTests.Run()));
        registry.Add("MapAmbientConditionTests.Run",()=>Task.FromResult(MapAmbientConditionTests.Run()));
        registry.Add("MapOverlayTests.Run",()=>Task.FromResult(MapOverlayTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("InspectedCompletedQuestsTests.RunAsync",InspectedCompletedQuestsTests.RunAsync);
        registry.Add("EnvironmentalHitTests.RunAsync",EnvironmentalHitTests.RunAsync);
        registry.Add("MapEnvironmentTests.Run",()=>Task.FromResult(MapEnvironmentTests.Run()));
        registry.Add("MapMetadataIndexTests.Run",()=>Task.FromResult(MapMetadataIndexTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("MapMechanismSessionTests.RunAsync",MapMechanismSessionTests.RunAsync);
        registry.Add("PreparedSceneryCacheTests.Run",()=>Task.FromResult(PreparedSceneryCacheTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("MapRenderPlanTests.Run",()=>Task.FromResult(MapRenderPlanTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("MapMechanismRenderingTests.Run",()=>Task.FromResult(MapMechanismRenderingTests.Run(RequiredAssets(),previews)),requiresAssets:true);
        registry.Add("MapMechanismAudioTests.Run",()=>Task.FromResult(MapMechanismAudioTests.Run(assets)));
        registry.Add("MapMechanismLiftTests.Run",()=>Task.FromResult(MapMechanismLiftTests.Run(assets,previews)));
        registry.Add("MapMechanismTests.Run",()=>Task.FromResult(MapMechanismTests.Run()));
        registry.Add("RadialEmissionTests.Run",()=>Task.FromResult(RadialEmissionTests.Run()));
        registry.Add("MapAmbientSessionTests.RunAsync",MapAmbientSessionTests.RunAsync);
        registry.Add("DesktopAmbientCorpusTests.Run",()=>Task.FromResult(DesktopAmbientCorpusTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("DesktopGlowParticleTests.Run",()=>Task.FromResult(DesktopGlowParticleTests.Run()));
        registry.Add("DesktopMapGlowAccentTests.Run",()=>Task.FromResult(DesktopMapGlowAccentTests.Run()));
        registry.Add("DesktopMapGlowVariantTests.Run",()=>Task.FromResult(DesktopMapGlowVariantTests.Run()));
        registry.Add("DesktopPlayerTileTests.Run",()=>Task.FromResult(DesktopPlayerTileTests.Run()));
        registry.Add("DesktopMapGlowTests.Run",()=>Task.FromResult(DesktopMapGlowTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopAmbientLightTests.Run",()=>Task.FromResult(DesktopAmbientLightTests.Run()));
        registry.Add("MapAmbientTests.Run",()=>Task.FromResult(MapAmbientTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("DesktopFlareTests.Run",()=>Task.FromResult(DesktopFlareTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopNoiseTests.Run",()=>Task.FromResult(DesktopNoiseTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopBeamTests.Run",()=>Task.FromResult(DesktopBeamTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopMapSpriteTests.Run",()=>Task.FromResult(DesktopMapSpriteTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopColumnTests.Run",()=>Task.FromResult(DesktopColumnTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("DesktopWaterTests.Run",()=>Task.FromResult(DesktopWaterTests.Run(RequiredAssets(),options.Previews)),requiresAssets:true);
        registry.Add("WeatherSoundTests.Run",()=>Task.FromResult(WeatherSoundTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("MapTrapTests.Run",()=>Task.FromResult(MapTrapTests.Run(RequiredAssets(),previews)),requiresAssets:true);
        registry.Add("MapLoopTests.Run",()=>Task.FromResult(MapLoopTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("desktop-map-effects","DesktopWaterTests.Run","DesktopColumnTests.Run","DesktopMapSpriteTests.Run","DesktopBeamTests.Run","DesktopNoiseTests.Run","DesktopFlareTests.Run","DesktopAmbientCorpusTests.Run","DesktopGlowParticleTests.Run","DesktopMapGlowAccentTests.Run","DesktopMapGlowVariantTests.Run","DesktopPlayerTileTests.Run","DesktopMapGlowTests.Run","DesktopAmbientLightTests.Run","MapAmbientConditionTests.Run");
        registry.Add("SceneryViewportTests.Run",()=>Task.FromResult(SceneryViewportTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("RewardNoticeTests.Run",()=>Task.FromResult(RewardNoticeTests.Run()));
        registry.Group("reward-notices","RewardNoticeTests.Run");
        registry.Add("ServerInformationTests.Run",()=>Task.FromResult(ServerInformationTests.Run()));
        registry.Group("server-information","ServerInformationTests.Run");
        registry.Add("GeneralSellPriceTests.Run",()=>Task.FromResult(GeneralSellPriceTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("general-resale","GeneralSellPriceTests.Run","ShopTests.Run");
        registry.Add("ResponsivenessTests.RunAsync",ResponsivenessTests.RunAsync);
        registry.Add("OfflineSessionFixtureTests.RunAsync",OfflineSessionFixtureTests.RunAsync);
        registry.Group("movement-runtime","OfflineSessionFixtureTests.RunAsync","HeldMovementTests.RunAsync","MovementPredictionTests.RunAsync","LocalWalkCadenceTests.Run","MotionHandoffTests.Run","dash");
        registry.Add("HeldMovementTests.RunAsync",HeldMovementTests.RunAsync);
        registry.Add("MotionHandoffTests.Run",()=>Task.FromResult(MotionHandoffTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("RasterSamplingTests.Run",()=>Task.FromResult(RasterSamplingTests.Run()));
        registry.Add("ZoomRenderingTests.Run",()=>Task.FromResult(ZoomRenderingTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("EntityDrawRangeTests.Run",()=>Task.FromResult(EntityDrawRangeTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("NpcVisibilityArtworkTests.Run",()=>Task.FromResult(NpcVisibilityArtworkTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("WorldRefreshTests.RunAsync",async()=>await WorldRefreshTests.RunAsync());
        registry.Add("WorldRefreshTests.RunPlaytestAsync",async()=>await WorldRefreshTests.RunPlaytestAsync());
        registry.Add("Protocol0459Tests.Run",()=>Task.FromResult(Protocol0459Tests.Run()));
        registry.Add("AuctionTests.RunAsync",AuctionTests.RunAsync);
        registry.Add("AuctionOverviewTests.RunAsync",AuctionOverviewTests.RunAsync);
        registry.Add("GiftBoxTests.RunAsync",GiftBoxTests.RunAsync);
        registry.Add("WorldInteractionTests.RunConcurrentMarketAsync",WorldInteractionTests.RunConcurrentMarketAsync);
        registry.Group("auction","AuctionTests.RunAsync","GiftBoxTests.RunAsync","WorldInteractionTests.RunConcurrentMarketAsync");
        registry.Add("ItemLookupTests.RunAsync",ItemLookupTests.RunAsync);
        registry.Group("item-lookup","ItemLookupTests.RunAsync");
        registry.Add("HuntRecoveryTests.Run",()=>Task.FromResult(HuntRecoveryTests.Run()));
        registry.Group("hunt-recovery","HuntRecoveryTests.Run");
        registry.Add("CleanupReliabilityTests.RunAsync",CleanupReliabilityTests.RunAsync);
        registry.Group("cleanup-reliability","CleanupReliabilityTests.RunAsync");
        registry.Add("DesktopLoadoutTests.RunAsync",DesktopLoadoutTests.RunAsync);
        registry.Add("DesktopCharacterDeletionTests.RunAsync",DesktopCharacterDeletionTests.RunAsync);
        registry.Add("DesktopCharacterDesignTests.RunAsync",DesktopCharacterDesignTests.RunAsync);
        registry.Add("DesktopRegistrationTests.RunAsync",DesktopRegistrationTests.RunAsync);
        registry.Add("RosterPasswordTests.RunAsync",RosterPasswordTests.RunAsync);
        registry.Add("DesktopRecoveryTests.RunAsync",DesktopRecoveryTests.RunAsync);
        registry.Add("DisplayPipelineTests.RunAsync",DisplayPipelineTests.RunAsync);
        registry.Group("display-pipeline","DisplayPipelineTests.RunAsync");
        registry.Add("RenderVisibilityTests.RunAsync",RenderVisibilityTests.RunAsync);
        registry.Group("render-visibility","RenderVisibilityTests.RunAsync");
        registry.Add("LibraryCompatibilityTests.Run",()=>Task.FromResult(LibraryCompatibilityTests.Run()));
        registry.Group("library-compatibility","LibraryCompatibilityTests.Run");
        registry.Add("ClientReliabilityTests.Run",()=>Task.FromResult(ClientReliabilityTests.Run()));
        registry.Group("client-reliability","ClientReliabilityTests.Run");
        registry.Add("SceneCullingTests.Run",()=>Task.FromResult(SceneCullingTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("scene-culling","SceneCullingTests.Run");
        registry.Add("ResourceEvidenceTests.Run",()=>Task.FromResult(ResourceEvidenceTests.Run()));
        registry.Group("resource-evidence","ResourceEvidenceTests.Run");
        registry.Add("P3Tests.RunAsync",()=>P3Tests.RunAsync(RequiredAssets(),previews));
        registry.Group("p3","P3Tests.RunAsync");
        registry.Add("PlayerGhostingTests.RunAsync",PlayerGhostingTests.RunAsync);
        registry.Group("player-ghosting","PlayerGhostingTests.RunAsync");
        registry.Add("RefactorBoundaryTests.RunAsync",RefactorBoundaryTests.RunAsync);
        registry.Group("refactor-boundaries","RefactorBoundaryTests.RunAsync");
        registry.Add("TerrainCacheTests.Run",()=>Task.FromResult(TerrainCacheTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("terrain-cache","TerrainCacheTests.Run");
        registry.Add("EnginePerformanceTests.Run",()=>Task.FromResult(EnginePerformanceTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("engine-performance","EnginePerformanceTests.Run");
        registry.Add("EngineOptimizationTests.Run",()=>Task.FromResult(EngineOptimizationTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("engine-optimizations","EngineOptimizationTests.Run");
        registry.Add("ClientCadenceTests.Run",()=>ClientCadenceTests.RunAsync(RequiredAssets()),requiresAssets:true);
        registry.Group("client-cadence","ClientCadenceTests.Run");
        registry.Add("WireFaultTests.RunAsync",WireFaultTests.RunAsync);
        registry.Group("wire-faults","WireFaultTests.RunAsync");
        registry.Add("HuntPathTests.Run",()=>Task.FromResult(HuntPathTests.Run()));
        registry.Add("ReuseBoundaryTests.Run",()=>Task.FromResult(ReuseBoundaryTests.Run()));
        registry.Group("reuse-boundaries","ReuseBoundaryTests.Run");
        registry.Add("CombatFeedbackTests.Run",()=>Task.FromResult(CombatFeedbackTests.Run(assets,previews)));
        registry.Group("combat-feedback","CombatFeedbackTests.Run");
        registry.Add("NpcScenePoseTests.Run",()=>Task.FromResult(NpcScenePoseTests.Run(assets,previews)));
        registry.Group("npc-scene-poses","NpcScenePoseTests.Run");
        registry.Add("WaterFillingTests.RunAsync",WaterFillingTests.RunAsync);
        registry.Group("water-filling","WaterFillingTests.RunAsync");
        registry.Add("BankControlTests.RunAsync",async()=>await BankControlTests.RunAsync(RequiredAssets()),requiresAssets:true);
        registry.Add("BankLockerUpgradeTests.RunAsync",async()=>await BankLockerUpgradeTests.RunAsync());
        registry.Group("bank-control","BankControlTests.RunAsync","BankLockerUpgradeTests.RunAsync");
        registry.Add("InventoryArrangementTests.Run",()=>Task.FromResult(InventoryArrangementTests.Run()));
        registry.Group("inventory-arrangement","InventoryArrangementTests.Run");
        registry.Add("WorldWriteDeadlineTests.RunAsync",WorldWriteDeadlineTests.RunAsync);
        registry.Group("write-deadlines","WorldWriteDeadlineTests.RunAsync");
        registry.Add("LocalWalkCadenceTests.Run",()=>Task.FromResult(LocalWalkCadenceTests.Run()));
        registry.Add("ExtendedPresentationTests.Run",()=>Task.FromResult(ExtendedPresentationTests.Run(assets)));
        registry.Group("extended-presentation","ExtendedPresentationTests.Run");
        registry.Add("WorldPresentationTests.Run",()=>Task.FromResult(WorldPresentationTests.Run(assets)));
        registry.Add("CharacterHopTests.Run",()=>Task.FromResult(CharacterHopTests.Run(assets)));
        registry.Add("SessionTaskSelectionTests.Run",async()=>await SessionTaskSelectionTests.RunAsync());
        registry.Add("PackedGraphicsTests.Run",()=>Task.FromResult(PackedGraphicsTests.Run(assets)));
        registry.Add("PerformancePipelineTests.Run",()=>Task.FromResult(PerformancePipelineTests.Run(assets)));
        registry.Add("PresentationCacheTests.Run",()=>Task.FromResult(PresentationCacheTests.Run(assets)));
        registry.Add("TileSkillTests.RunAsync",async()=>await TileSkillTests.RunAsync(assets));
        registry.Add("ItemUseTests.RunAuraPotionAsync",async()=>await ItemUseTests.RunAuraPotionAsync());
        registry.Add("NpcCombatOutcomeTests.Run",()=>Task.FromResult(NpcCombatOutcomeTests.Run()));
        registry.Add("DiscoverSkillTests.RunAsync",async()=>await DiscoverSkillTests.RunAsync(assets));
        registry.Add("NpcSkillTests.RunAsync",async()=>await NpcSkillTests.RunAsync(assets));
        registry.Add("NpcEffectTests.Run",()=>Task.FromResult(NpcEffectTests.Run(assets)));
        registry.Add("PlayerEffectTests.Run",()=>Task.FromResult(PlayerEffectTests.Run(assets)));
        registry.Add("NpcIdleTests.Run",()=>Task.FromResult(NpcIdleTests.Run(assets)));
        registry.Add("MedikitTests.RunAsync",async()=>await MedikitTests.RunAsync(assets));
        registry.Add("MapDownloadTests.RunAsync",async()=>await MapDownloadTests.RunAsync());
        registry.Add("AttackMovementTests.RunAsync",AttackMovementTests.RunAsync);
        registry.Add("HumanVerificationTests.RunAsync",HumanVerificationTests.RunAsync);
        registry.Group("human-verification","HumanVerificationTests.RunAsync");
        registry.Add("MovementPredictionTests.RunAsync",MovementPredictionTests.RunAsync);
        registry.Add("AttackEligibilityTests.RunAsync",async()=>await AttackEligibilityTests.RunAsync(assets));
        registry.Add("PlayerDamageSkillTests.RunAsync",async()=>await PlayerDamageSkillTests.RunAsync(assets));
        registry.Add("PlayerHealSkillTests.RunAsync",async()=>await PlayerHealSkillTests.RunAsync(assets));
        registry.Add("AreaPartySkillTests.RunAsync",async()=>await AreaPartySkillTests.RunAsync(assets));
        registry.Add("TerrainViewportTests.Run",()=>Task.FromResult(TerrainViewportTests.Run()));
        registry.Add("PreparedSelfSkillTests.RunAsync",async()=>await PreparedSelfSkillTests.RunAsync(assets));
        registry.Add("SelfSkillTests.RunAsync",async()=>await SelfSkillTests.RunAsync(assets));
        registry.Add("TileEffectTests.Run",()=>Task.FromResult(TileEffectTests.Run(assets)));
        registry.Add("SceneEffectTests.Run",()=>Task.FromResult(SceneEffectTests.Run(assets,previews)));
        registry.Add("QuestLimitTests.Run",()=>Task.FromResult(QuestLimitTests.Run(assets)));
        registry.Add("P2Tests.RunAsync",async()=>await P2Tests.RunAsync(RequiredAssets()),requiresAssets:true);
        registry.Add("ShootingPoseTests.Run",()=>Task.FromResult(ShootingPoseTests.Run(assets,previews)));
        registry.Add("SceneItemTests.Run",()=>Task.FromResult(SceneItemTests.Run(assets)));
        registry.Add("GuideChatTests.RunAsync",async()=>await GuideChatTests.RunAsync());
        registry.Add("NpcAttackMotionTests.Run",()=>Task.FromResult(NpcAttackMotionTests.Run()));
        registry.Add("NpcStatusTests.Run",()=>Task.FromResult(NpcStatusTests.Run(assets,previews)));
        registry.Add("TicketChargeTests.Run",()=>Task.FromResult(TicketChargeTests.Run(assets)));
        registry.Add("ItemUseTests.RunTicketChargeAsync",async()=>await ItemUseTests.RunTicketChargeAsync());
        registry.Add("QuestTaskNoticeTests.Run",()=>Task.FromResult(QuestTaskNoticeTests.Run()));
        registry.Add("QuestNotificationTests.Run",()=>Task.FromResult(QuestNotificationTests.Run(assets)));
        registry.Add("ItemUseTests.RunSoundBoxAsync",async()=>await ItemUseTests.RunSoundBoxAsync());
        registry.Add("SceneSoundTests.Run",()=>Task.FromResult(SceneSoundTests.Run(assets)));
        registry.Add("InventoryContainmentTests.Run",()=>Task.FromResult(InventoryContainmentTests.Run()));
        registry.Add("MapDictionaryTests.Run",()=>Task.FromResult(MapDictionaryTests.Run()));
        registry.Add("SkillChantTests.Run",()=>Task.FromResult(SkillChantTests.Run()));
        registry.Add("NpcSpeechTests.Run",()=>Task.FromResult(NpcSpeechTests.Run(assets)));
        registry.Add("ItemUseTests.RunFairysodaAsync",async()=>await ItemUseTests.RunFairysodaAsync());
        registry.Add("TrainerLifecycleTests.RunAsync",async()=>await TrainerLifecycleTests.RunAsync());
        registry.Add("NpcAttackVariantTests.Run",()=>Task.FromResult(NpcAttackVariantTests.Run()));
        registry.Add("GroundAppearanceTests.Run",()=>Task.FromResult(GroundAppearanceTests.Run()));
        registry.Add("ServerChatVariantTests.Run",()=>Task.FromResult(ServerChatVariantTests.Run()));
        registry.Add("SkillVitalTests.Run",()=>Task.FromResult(SkillVitalTests.Run()));
        registry.Add("DocumentItemTests.RunAsync",async()=>await DocumentItemTests.RunAsync(assets));
        registry.Add("PartyControlTests.RunAsync",async()=>await PartyControlTests.RunAsync());
        registry.Add("PartyInvitationTests.RunAsync",async()=>await PartyInvitationTests.RunAsync());
        registry.Add("PartyChatTests.RunAsync",async()=>await PartyChatTests.RunAsync());
        registry.Add("DesktopGuildTests.RunAsync",DesktopGuildTests.RunAsync);
        registry.Add("SocialImportTests.RunAsync",SocialImportTests.RunAsync);
        registry.Add("DesktopSocialTests.RunAsync",DesktopSocialTests.RunAsync);
        registry.Add("CharacterInquiryTests.RunAsync",CharacterInquiryTests.RunAsync);
        registry.Add("SpawnRegistrationTests.RunAsync",SpawnRegistrationTests.RunAsync);
        registry.Add("WorldChannelTests.RunAsync",WorldChannelTests.RunAsync);
        registry.Add("WorldJournalOfferTests.RunAsync",WorldJournalOfferTests.RunAsync);
        registry.Add("SpawnRegistrationTests.CheckMap",()=>Task.FromResult(SpawnRegistrationTests.CheckMap(RequiredAssets())),requiresAssets:true);
        registry.Add("CombatSlotTests.RunAsync",CombatSlotTests.RunAsync);
        registry.Add("ZeroNpcInteractionTests.RunAsync",ZeroNpcInteractionTests.RunAsync);
        registry.Add("NpcDeskTests.RunAsync",NpcDeskTests.RunAsync);
        registry.Add("MarriageTests.RunAsync",MarriageTests.RunAsync);
        registry.Add("BountyPackTests.RunAsync",()=>BountyPackTests.RunAsync(RequiredAssets()));
        registry.Add("InnTests.RunAsync",InnTests.RunAsync);
        registry.Add("BarberTests.RunAsync",BarberTests.RunAsync);
        registry.Add("OnlinePlayersTests.RunAsync",async()=>await OnlinePlayersTests.RunAsync());
        registry.Add("BoardWriteTests.RunAsync",async()=>await BoardWriteTests.RunAsync());
        registry.Add("TextItemTests.RunAsync",async()=>await TextItemTests.RunAsync());
        registry.Add("ClassResetTests.RunAsync",async()=>await ClassResetTests.RunAsync());
        registry.Add("dash",()=>DashTests.RunAsync(assets,previews));
        registry.Add("world-feedback",()=>Task.FromResult(WorldFeedbackTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("TrainerTests.Models",()=>Task.FromResult(TrainerTests.Models()));
        registry.Add("WeaponArtworkTests.Run",()=>Task.FromResult(WeaponArtworkTests.Run(RequiredAssets(),previews)),requiresAssets:true);
        registry.Add("ObjectInteractionTests.RunAsync",async()=>await ObjectInteractionTests.RunAsync(RequiredAssets()),requiresAssets:true);
        registry.Add("CollectionTests.RunAsync",async()=>await CollectionTests.RunAsync(RequiredAssets()),requiresAssets:true);
        registry.Add("WorldInteractionTests.RunHarvestAsync",async()=>await WorldInteractionTests.RunHarvestAsync());
        registry.Add("SpeechTests.Run",()=>Task.FromResult(SpeechTests.Run(RequiredAssets(),speechFile)),requiresAssets:true);
        registry.Add("QuestTests.Run",()=>Task.FromResult(QuestTests.Run()));
        registry.Add("QuestHistoryTests.RunAsync",async()=>await QuestHistoryTests.RunAsync());
        registry.Add("WorldInteractionTests.RunQuestDialogueAsync",async()=>await WorldInteractionTests.RunQuestDialogueAsync());
        registry.Add("ItemUseTests.RunResetAsync",async()=>await ItemUseTests.RunResetAsync());
        registry.Add("ItemUseTests.RunKnowledgeAsync",async()=>await ItemUseTests.RunKnowledgeAsync());
        registry.Add("ItemUseTests.RunCureAsync",async()=>await ItemUseTests.RunCureAsync());
        registry.Add("SkillsTests.RunAsync",async()=>await SkillsTests.RunAsync(assets));
        registry.Add("ItemUseTests.RunHairAsync",async()=>await ItemUseTests.RunHairAsync());
        registry.Add("ChatTests.RunAsync",async()=>await ChatTests.RunAsync());
        registry.Add("GlobalChatTests.RunAsync",async()=>await GlobalChatTests.RunAsync());
        registry.Add("ChatModerationTests.RunAsync",async()=>await ChatModerationTests.RunAsync());
        registry.Add("TransferTests.RunAsync",async()=>await TransferTests.RunAsync());
        registry.Add("WorldInteractionTests.RunDeathAsync",async()=>await WorldInteractionTests.RunDeathAsync());
        registry.Add("WorldInteractionTests.RunPickupAsync",async()=>await WorldInteractionTests.RunPickupAsync());
        registry.Add("HuntPositioningTests.Run",()=>Task.FromResult(HuntPositioningTests.Run()));
        registry.Add("WorldInteractionTests.RunFightAsync",async()=>await WorldInteractionTests.RunFightAsync());
        registry.Add("WorldInteractionTests.RunRoutingAsync",async()=>await WorldInteractionTests.RunRoutingAsync());
        registry.Add("WorldInteractionTests.RunStalledPlaytestAsync",async()=>await WorldInteractionTests.RunStalledPlaytestAsync());
        registry.Add("PlaytestTests.Run",()=>Task.FromResult(PlaytestTests.Run()));
        registry.Add("RestSiteTests.Run",()=>Task.FromResult(RestSiteTests.Run()));
        registry.Add("PlaytestMapHazardsTests.Run",()=>Task.FromResult(PlaytestMapHazardsTests.Run()));
        registry.Add("PlaytestDropControlTests.RunAsync",PlaytestDropControlTests.RunAsync);
        registry.Add("JournalControlTests.RunAsync",JournalControlTests.RunAsync);
        registry.Add("SessionFlowTests.RunAsync",async()=>await SessionFlowTests.RunAsync());
        registry.Add("NpcPlacementTests.Run",()=>Task.FromResult(NpcPlacementTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Group("npc-placement","NpcPlacementTests.Run");
        registry.Add("SceneryTests.Run",()=>Task.FromResult(SceneryTests.Run(RequiredAssets(),previews)),requiresAssets:true);
        registry.Add("LockerInteractionTests.RunRender",()=>Task.FromResult(LockerInteractionTests.RunRender(RequiredAssets())),requiresAssets:true);
        registry.Add("LockerInteractionTests.RunAsync",async()=>await LockerInteractionTests.RunAsync());
        registry.Add("ItemUseTests.RunExperienceAsync",async()=>await ItemUseTests.RunExperienceAsync());
        registry.Add("LockerTests.Run",()=>Task.FromResult(LockerTests.Run()));
        registry.Add("CutsceneTests.Run",()=>Task.FromResult(CutsceneTests.Run(assets)));
        registry.Add("CutsceneTests.RunSessionAsync",async()=>await CutsceneTests.RunSessionAsync());
        registry.Add("StatTrainingTests.RunAsync",async()=>await StatTrainingTests.RunAsync());
        registry.Add("AttributeTests.Run",()=>Task.FromResult(AttributeTests.Run()));
        registry.Add("ProgressionTests.Run",()=>Task.FromResult(ProgressionTests.Run()));
        registry.Add("ItemUseTests.RunOrdinaryAsync",async()=>await ItemUseTests.RunOrdinaryAsync());
        registry.Add("EquipmentInteractionTests.RunAsync",async()=>await EquipmentInteractionTests.RunAsync());
        registry.Add("TransportPublicationTests.Run",()=>Task.FromResult(TransportPublicationTests.Run(RequiredAssets())),requiresAssets:true);
        registry.Add("TransportSessionTests.RunAsync",TransportSessionTests.RunAsync);
        registry.Add("TransportEligibilityTests.Run",()=>Task.FromResult(TransportEligibilityTests.Run()));
        registry.Add("CoreModelTests.RunAsync",async()=>await CoreModelTests.RunAsync());
        registry.Add("TestSuiteRunnerTests.Run",()=>Task.FromResult(TestSuiteRunnerTests.Run()));
        registry.Add("ShopTests.Run",()=>Task.FromResult(ShopTests.Run()));
        registry.Add("WorldInteractionTests.RunRemainingAsync",async()=>await WorldInteractionTests.RunRemainingAsync());
        registry.Add("CoreAssetTests.QuestAssets",()=>Task.FromResult(CoreAssetTests.QuestAssets(RequiredAssets())),requiresAssets:true);
        registry.Add("CoreAssetTests.Assets",()=>Task.FromResult(CoreAssetTests.Assets(RequiredAssets())),requiresAssets:true);
        registry.Add("CoreAssetTests.WeaponAssets",()=>Task.FromResult(CoreAssetTests.WeaponAssets(RequiredAssets())),requiresAssets:true);
        registry.Add("CoreAssetTests.ResourceReferenceAssets",()=>Task.FromResult(CoreAssetTests.ResourceReferenceAssets(RequiredAssets())),requiresAssets:true);
        registry.Add("CoreAssetTests.PickingAssets",()=>Task.FromResult(CoreAssetTests.PickingAssets(RequiredAssets())),requiresAssets:true);
        registry.Add("PcmWavePitchTests.Run",()=>Task.FromResult(PcmWavePitchTests.Run(assets)));
        registry.Group("pcm-pitch","PcmWavePitchTests.Run");
        registry.Group("performance-pipeline","PerformancePipelineTests.Run");
        registry.Group("presentation-cache","PresentationCacheTests.Run");
        registry.Group("tile-skills","TileSkillTests.RunAsync");
        registry.Group("aura-potions","ItemUseTests.RunAuraPotionAsync");
        registry.Group("npc-combat-outcomes","NpcCombatOutcomeTests.Run");
        registry.Group("discover-skills","DiscoverSkillTests.RunAsync");
        registry.Group("npc-skills","NpcSkillTests.RunAsync");
        registry.Group("npc-effects","NpcEffectTests.Run");
        registry.Group("player-effects","PlayerEffectTests.Run");
        registry.Group("npc-idle","NpcIdleTests.Run");
        registry.Group("medikit","MedikitTests.RunAsync");
        registry.Group("map-downloads","MapDownloadTests.RunAsync");
        registry.Group("player-damage-skills","PlayerDamageSkillTests.RunAsync");
        registry.Group("player-heal-skills","PlayerHealSkillTests.RunAsync");
        registry.Group("area-party-skills","AreaPartySkillTests.RunAsync");
        registry.Group("terrain-viewport","TerrainViewportTests.Run");
        registry.Group("prepared-self-skills","PreparedSelfSkillTests.RunAsync");
        registry.Group("self-skills","SelfSkillTests.RunAsync");
        registry.Group("tile-effects","TileEffectTests.Run");
        registry.Group("p0","client-reliability","write-deadlines","runner","SessionTaskSelectionTests.Run","CoreModelTests.RunAsync","LocalWalkCadenceTests.Run","WorldInteractionTests.RunRemainingAsync","death","fight","npc-attack-variants","inventory-containment","ticket-charges","quest-dialogue","pickup","transfers");
        registry.Group("p1","skill-resources","runner","AttackMovementTests.RunAsync","AttackEligibilityTests.RunAsync","skills","prepared-self-skills","SelfSkillTests.RunAsync","AreaPartySkillTests.RunAsync","PlayerDamageSkillTests.RunAsync","PlayerHealSkillTests.RunAsync","TileSkillTests.RunAsync","NpcSkillTests.RunAsync","DiscoverSkillTests.RunAsync","MapDownloadTests.RunAsync","shooting-poses");
        registry.Group("scene-effects","SceneEffectTests.Run");
        registry.Group("quest-limits","QuestLimitTests.Run");
        registry.Add("SkillResourceTests.Run",()=>Task.FromResult(SkillResourceTests.Run(assets)));
        registry.Group("skill-resources","SkillResourceTests.Run","skill-vitals");
        registry.Group("p2","P2Tests.RunAsync","quest-notifications","quest-limits","QuestTests.Run");
        registry.Group("shooting-poses","ShootingPoseTests.Run");
        registry.Group("scene-items","SceneItemTests.Run");
        registry.Group("guide-chat","GuideChatTests.RunAsync");
        registry.Group("npc-motion","NpcAttackMotionTests.Run");
        registry.Group("npc-status","NpcStatusTests.Run");
        registry.Group("ticket-charges","TicketChargeTests.Run","ItemUseTests.RunTicketChargeAsync");
        registry.Group("quest-task-notices","QuestTaskNoticeTests.Run");
        registry.Group("quest-notifications","QuestNotificationTests.Run");
        registry.Group("sound-box","ItemUseTests.RunSoundBoxAsync");
        registry.Group("scene-sounds","SceneSoundTests.Run");
        registry.Group("inventory-containment","InventoryContainmentTests.Run");
        registry.Group("map-dictionary","MapDictionaryTests.Run");
        registry.Group("skill-chants","SkillChantTests.Run");
        registry.Group("npc-speech","NpcSpeechTests.Run");
        registry.Group("fairysoda","ItemUseTests.RunFairysodaAsync");
        registry.Group("trainer","TrainerLifecycleTests.RunAsync");
        registry.Group("npc-attack-variants","NpcAttackVariantTests.Run");
        registry.Group("ground-appearance","GroundAppearanceTests.Run");
        registry.Group("server-chat-variants","ServerChatVariantTests.Run");
        registry.Group("skill-vitals","SkillVitalTests.Run");
        registry.Group("documents","DocumentItemTests.RunAsync");
        registry.Group("party-controls","PartyControlTests.RunAsync");
        registry.Group("party-invitations","PartyInvitationTests.RunAsync");
        registry.Group("party-chat","PartyChatTests.RunAsync");
        registry.Group("online-players","OnlinePlayersTests.RunAsync");
        registry.Group("board-write","BoardWriteTests.RunAsync");
        registry.Group("text-items","TextItemTests.RunAsync");
        registry.Group("class-reset","ClassResetTests.RunAsync");
        registry.Group("trainer-models","TrainerTests.Models");
        registry.Group("weapon-standing","WeaponArtworkTests.Run");
        registry.Group("objects","ObjectInteractionTests.RunAsync");
        registry.Add("GroundResourceTests.RunAsync",async()=>await GroundResourceTests.RunAsync());
        registry.Group("ground-resources","GroundResourceTests.RunAsync");
        registry.Group("collections","CollectionTests.RunAsync");
        registry.Group("harvest","WorldInteractionTests.RunHarvestAsync");
        registry.Group("speech","SpeechTests.Run");
        registry.Group("history","QuestTests.Run","QuestHistoryTests.RunAsync");
        registry.Group("quest-dialogue","QuestTests.Run","WorldInteractionTests.RunQuestDialogueAsync");
        registry.Group("reset-items","ItemUseTests.RunResetAsync");
        registry.Group("knowledge-items","ItemUseTests.RunKnowledgeAsync");
        registry.Group("cure","ItemUseTests.RunCureAsync");
        registry.Group("skills","SkillsTests.RunAsync");
        registry.Group("hair","ItemUseTests.RunHairAsync");
        registry.Group("chat","ChatTests.RunAsync","GlobalChatTests.RunAsync","ChatModerationTests.RunAsync");
        registry.Group("transfers","TransferTests.RunAsync");
        registry.Group("death","WorldInteractionTests.RunDeathAsync");
        registry.Group("pickup","WorldInteractionTests.RunPickupAsync");
        registry.Group("positioning","HuntPositioningTests.Run");
        registry.Add("ItemCooldownTests.Run",()=>Task.FromResult(ItemCooldownTests.Run()));
        registry.Group("item-cooldowns","ItemCooldownTests.Run");
        registry.Add("CornerEscapeTests.Run",()=>Task.FromResult(CornerEscapeTests.Run()));
        registry.Group("corner-escape","CornerEscapeTests.Run");
        registry.Add("RecoveryExitTests.Run",()=>Task.FromResult(RecoveryExitTests.Run()));
        registry.Group("room-recovery","RecoveryExitTests.Run");
        registry.Add("EmergencyMeleeTests.RunAsync",async()=>await EmergencyMeleeTests.RunAsync());
        registry.Group("emergency-melee","EmergencyMeleeTests.RunAsync");
        registry.Group("fight","WorldInteractionTests.RunFightAsync");
        registry.Group("playtest-routing","WorldInteractionTests.RunRoutingAsync");
        registry.Group("playtest-stall","WorldInteractionTests.RunStalledPlaytestAsync");
        registry.Add("WorldInteractionTests.RunMiningGuardAsync",async()=>await WorldInteractionTests.RunMiningGuardAsync());
        registry.Group("mining-control","WorldInteractionTests.RunMiningGuardAsync");
        registry.Group("playtest","HuntPathTests.Run","PlaytestTests.Run","PlaytestMapHazardsTests.Run","PlaytestDropControlTests.RunAsync","WorldInteractionTests.RunMiningGuardAsync");
        registry.Group("rest-site","RestSiteTests.Run");
        registry.Group("world-refresh","WorldRefreshTests.RunAsync","WorldRefreshTests.RunPlaytestAsync");
        registry.Group("login","SessionFlowTests.RunAsync");
        registry.Group("scenery","SceneryTests.Run");
        registry.Group("locker-render","LockerInteractionTests.RunRender");
        registry.Group("locker-session","LockerTests.Run","LockerInteractionTests.RunAsync");
        registry.Group("special-items","ItemUseTests.RunExperienceAsync");
        registry.Group("locker","LockerTests.Run");
        registry.Group("cutscene","CutsceneTests.Run","CutsceneTests.RunSessionAsync");
        registry.Group("training","StatTrainingTests.RunAsync");
        registry.Group("attributes","AttributeTests.Run","ProgressionTests.Run");
        registry.Group("items",
            "ItemUseTests.RunAuraPotionAsync",
            "ItemUseTests.RunSoundBoxAsync",
            "ItemUseTests.RunFairysodaAsync",
            "ItemUseTests.RunExperienceAsync",
            "ItemUseTests.RunHairAsync",
            "ItemUseTests.RunCureAsync",
            "ItemUseTests.RunKnowledgeAsync",
            "ItemUseTests.RunResetAsync",
            "ItemUseTests.RunOrdinaryAsync");
        registry.Group("equipment","EquipmentInteractionTests.RunAsync");
        registry.Group("transport","TransportEligibilityTests.Run","TransportPublicationTests.Run","TransportSessionTests.RunAsync");
        registry.Group("core-models","CoreModelTests.RunAsync","HuntPositioningTests.Run","LocalWalkCadenceTests.Run","CharacterHopTests.Run","WorldPresentationTests.Run");
        registry.Group("runner","TestSuiteRunnerTests.Run");
        registry.Group("default",
            "ServerInformationTests.Run",
            "OfflineSessionFixtureTests.RunAsync",
            "ClientCadenceTests.Run",
            "EngineOptimizationTests.Run",
            "TerrainCacheTests.Run",
            "CleanupReliabilityTests.RunAsync",
            "DisplayPipelineTests.RunAsync",
            "RenderVisibilityTests.RunAsync",
            "LibraryCompatibilityTests.Run",
            "ClientReliabilityTests.Run",
            "HumanVerificationTests.RunAsync",
            "PlayerGhostingTests.RunAsync",
            "RefactorBoundaryTests.RunAsync",
            "ReuseBoundaryTests.Run",
            "WireFaultTests.RunAsync",
            "HuntPathTests.Run",
            "InventoryArrangementTests.Run",
            "AttackMovementTests.RunAsync",
            "MovementPredictionTests.RunAsync",
            "AttackEligibilityTests.RunAsync",
            "PlayerDamageSkillTests.RunAsync",
            "SessionTaskSelectionTests.Run",
            "WorldWriteDeadlineTests.RunAsync",
            "PcmWavePitchTests.Run",
            "PerformancePipelineTests.Run",
            "PresentationCacheTests.Run",
            "InventoryContainmentTests.Run",
            "MapDictionaryTests.Run",
            "SkillChantTests.Run",
            "NpcSpeechTests.Run",
            "ServerChatVariantTests.Run",
            "GroundAppearanceTests.Run",
            "NpcAttackVariantTests.Run",
            "SkillVitalTests.Run",
            "SkillResourceTests.Run",
            "DocumentItemTests.RunAsync",
            "PartyControlTests.RunAsync",
            "PartyInvitationTests.RunAsync",
            "PartyChatTests.RunAsync",
            "TextItemTests.RunAsync",
            "ClassResetTests.RunAsync",
            "BoardWriteTests.RunAsync",
            "OnlinePlayersTests.RunAsync",
            "TrainerLifecycleTests.RunAsync",
            "ChatModerationTests.RunAsync",
            "ChatTests.RunAsync",
            "GlobalChatTests.RunAsync",
            "SkillsTests.RunAsync",
            "StatTrainingTests.RunAsync",
            "LockerTests.Run",
            "MapDownloadTests.RunAsync",
            "CombatFeedbackTests.Run",
            "NpcScenePoseTests.Run",
            "CutsceneTests.Run",
            "CutsceneTests.RunSessionAsync",
            "AttributeTests.Run",
            "ProgressionTests.Run",
            "ItemUseTests.RunAuraPotionAsync",
            "ItemUseTests.RunSoundBoxAsync",
            "ItemUseTests.RunFairysodaAsync",
            "ItemUseTests.RunExperienceAsync",
            "ItemUseTests.RunHairAsync",
            "ItemUseTests.RunCureAsync",
            "ItemUseTests.RunKnowledgeAsync",
            "ItemUseTests.RunResetAsync",
            "ItemUseTests.RunOrdinaryAsync",
            "QuestTests.Run",
            "QuestHistoryTests.RunAsync",
            "ShopTests.Run",
            "PlaytestTests.Run",
            "TerrainViewportTests.Run",
            "SelfSkillTests.RunAsync",
            "TileEffectTests.Run",
            "SceneEffectTests.Run",
            "SceneSoundTests.Run",
            "ShootingPoseTests.Run",
            "SceneItemTests.Run",
            "QuestNotificationTests.Run",
            "QuestTaskNoticeTests.Run",
            "TicketChargeTests.Run",
            "NpcStatusTests.Run",
            "NpcAttackMotionTests.Run",
            "QuestLimitTests.Run",
            "GuideChatTests.RunAsync",
            "SessionFlowTests.RunAsync",
            "WorldInteractionTests.RunFightAsync",
            "WorldInteractionTests.RunRoutingAsync",
            "WorldInteractionTests.RunRemainingAsync",
            "WorldInteractionTests.RunPickupAsync",
            "WorldInteractionTests.RunDeathAsync",
            "WorldInteractionTests.RunHarvestAsync",
            "WorldInteractionTests.RunQuestDialogueAsync",
            "EquipmentInteractionTests.RunAsync",
            "CoreModelTests.RunAsync",
            "LocalWalkCadenceTests.Run",
            "CharacterHopTests.Run",
            "WorldPresentationTests.Run",
            "SceneCullingTests.Run",
            "ResourceEvidenceTests.Run",
            "ExtendedPresentationTests.Run",
            "HuntPositioningTests.Run",
            "TestSuiteRunnerTests.Run");
        registry.Group("core-quest-assets","CoreAssetTests.QuestAssets");
        registry.Group("core-assets","CoreAssetTests.Assets","SceneryTests.Run","SpeechTests.Run");
        registry.Group("core-weapon-assets","CoreAssetTests.WeaponAssets");
        registry.Group("core-picking-assets","CoreAssetTests.PickingAssets");
        registry.Group("iphone-regressions","OfflineSessionFixtureTests.RunAsync","NpcPlacementTests.Run","MovementPredictionTests.RunAsync","LocalWalkCadenceTests.Run","SessionTaskSelectionTests.Run","AttackMovementTests.RunAsync","SceneryTests.Run","InventoryArrangementTests.Run","PackedGraphicsTests.Run","AttackEligibilityTests.RunAsync","PresentationCacheTests.Run");
        registry.Group("quick","inventory-arrangement","runner","core-models","inventory-containment","map-dictionary","terrain-viewport");
        registry.Group("full",registry.Names.Where(name=>name!="default" && name!="quick").ToArray());
        return registry;
    }
}
