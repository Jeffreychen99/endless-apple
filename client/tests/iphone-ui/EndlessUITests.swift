import XCTest

final class EndlessUITests: XCTestCase {
    let app = XCUIApplication(bundleIdentifier: "dev.endlessapple.client")
    override func setUpWithError() throws { continueAfterFailure = false }
    override func tearDownWithError() throws { app.terminate() }

    func testCompletedNpcFeedbackKeepsControlsUsable() {
        app.launchArguments=["--hud-preview","--dialogue-completed-preview"];app.launch()
        let notice=app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.waitForExistence(timeout:30))
        XCTAssertEqual(notice.label,"Completed: Training")
        let move=app.buttons["Move southeast"],before=Int(app.buttons["Move southeast"].value as? String ?? "0") ?? 0
        move.press(forDuration:1.2)
        XCTAssertGreaterThanOrEqual((Int(move.value as? String ?? "0") ?? 0)-before,3)
        XCTAssertFalse(app.otherElements["quest-dialogue"].exists)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Completed tutorial feedback keeps world and controls available";image.lifetime = .keepAlways;add(image)
    }

    func testServerInformationScrollAndDismiss() {
        app.launchArguments=["--hud-preview","--server-information-preview"];app.launch()
        let dialog=app.otherElements["server-information"]
        XCTAssertTrue(dialog.waitForExistence(timeout:30))
        XCTAssertEqual(app.staticTexts["server-information-title"].label,"A curious passage")
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Server information uses bounded original wood dialog";image.lifetime = .keepAlways;add(image)
        app.scrollViews["server-information-scroll"].swipeUp()
        XCTAssertTrue(app.buttons["server-information-close"].isHittable)
        app.buttons["server-information-close"].tap()
        XCTAssertFalse(dialog.exists)
        let move=app.buttons["Move southeast"]
        XCTAssertTrue(move.isHittable)
        move.press(forDuration:0.5)
        XCTAssertFalse(dialog.exists,"Ordinary HUD refresh must not reopen dismissed information")
    }

    func testWaitingDialogueDoesNotStopHeldMovement() {
        app.launchArguments=["--hud-preview","--dialogue-wait-preview"];app.launch()
        let notice=app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.waitForExistence(timeout:30))
        XCTAssertTrue(notice.label.contains("Waiting for dialogue"))
        let move=app.buttons["Move southeast"]
        let before=move.value as? String
        move.press(forDuration:1.2)
        XCTAssertGreaterThanOrEqual((Int(move.value as? String ?? "0") ?? 0)-(Int(before ?? "0") ?? 0),3,
            "Held movement must repeat across pending-dialogue HUD refreshes")
        let moved=XCTAttachment(screenshot:XCUIScreen.main.screenshot());moved.name="Movement remains responsive through repeated pending-dialogue HUD updates";moved.lifetime = .keepAlways;add(moved)
        XCTAssertFalse(app.otherElements["quest-dialogue"].exists)
    }

    func testPacyDeviceTapGivesSubtleHint() {
        app.launchArguments=["--hud-preview","--pacy-device-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Device hit "),evaluatedWith:world);waitForExpectations(timeout:10)
        let hit=(world.value as? String ?? "").components(separatedBy:"Device hit ").last!.components(separatedBy:",")
        XCTAssertEqual(hit.count,2)
        guard hit.count==2,let x=Double(hit[0]),let y=Double(hit[1]) else {return XCTFail("Missing synthetic device picking coordinate")}
        world.coordinate(withNormalizedOffset:CGVector(dx:x,dy:y)).tap()
        let hint=app.staticTexts["hud-notice"]
        XCTAssertTrue(hint.waitForExistence(timeout:5))
        XCTAssertTrue(hint.label.contains("Perhaps someone knows its purpose"))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Pacy Cave device gives a quiet clue without claiming a quest outcome";image.lifetime = .keepAlways;add(image)
    }

    func testPacyCaveQuestDeviceDescription() {
        app.launchArguments=["--hud-preview","--pacy-device-preview"];app.launch()
        let map=app.buttons["hud-map"]
        XCTAssertTrue(map.waitForExistence(timeout:30));map.tap()
        let marker=app.buttons["map-marker-object-17-37"]
        XCTAssertTrue(marker.waitForExistence(timeout:10))
        XCTAssertTrue(marker.label.contains("Quest device"))
        let grid=app.otherElements["map-grid"],frame=marker.frame
        grid.coordinate(withNormalizedOffset:CGVector(dx:0,dy:0)).withOffset(CGVector(dx:frame.midX-grid.frame.minX,dy:frame.midY-grid.frame.minY)).tap()
        let details=app.otherElements["map-detail-object-17-37"]
        XCTAssertTrue(details.waitForExistence(timeout:5))
        XCTAssertTrue(details.label.contains("Close Map and tap nearby"))
        XCTAssertTrue(details.label.contains("Quest progress may be required"))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Pacy Cave quest device with interaction guidance";image.lifetime = .keepAlways;add(image)
    }

    func testShopAndPaperdollItemStats() {
        app.launchArguments=["--hud-preview","--shop-preview","--shop-stats-preview"];app.launch()
        let buy=app.buttons.matching(NSPredicate(format:"label BEGINSWITH %@","Buy items")).firstMatch
        XCTAssertTrue(buy.waitForExistence(timeout:30));buy.tap()
        let stats=app.buttons.matching(NSPredicate(format:"label CONTAINS %@","Base stats")).firstMatch
        XCTAssertTrue(stats.waitForExistence(timeout:5));XCTAssertTrue(stats.label.contains("Damage"))
        let shop=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shop.name="Shop item name price and base stats";shop.lifetime = .keepAlways;add(shop)
        app.terminate()
        for args in [["--hud-preview","--equipment-preview"],["--hud-preview","--player-options-preview","--remote-paperdoll-preview"]] {
            app.launchArguments=args;app.launch()
            if args.contains("--equipment-preview") {
                let paperdoll=app.buttons["hud-paperdoll"]
                XCTAssertTrue(paperdoll.waitForExistence(timeout:30));paperdoll.tap()
            }
            let weapon=app.images["paperdoll-slot-Weapon"]
            XCTAssertTrue(weapon.waitForExistence(timeout:30));let originalFrame=weapon.frame;weapon.tap()
            XCTAssertEqual(weapon.frame,originalFrame,"Inspecting an item must not resize the paperdoll")
            let detail=app.staticTexts["paperdoll-item-details"]
            XCTAssertTrue(detail.waitForExistence(timeout:5));XCTAssertTrue(detail.label.contains("Old Choppy"));XCTAssertTrue(detail.label.contains("Damage"))
            XCTAssertTrue(weapon.label.contains("Old Choppy"),"Inspecting must not unequip")
            let paper=XCTAttachment(screenshot:XCUIScreen.main.screenshot());paper.name="Paperdoll tap shows item name and base stats";paper.lifetime = .keepAlways;add(paper)
            app.terminate()
        }
    }

    func testUnlistedPublishedValueSale() {
        app.launchArguments=["--hud-preview","--shop-preview","--shop-general-sale-preview"];app.launch()
        let sell=app.buttons.matching(NSPredicate(format:"label BEGINSWITH %@","Sell items")).firstMatch
        XCTAssertTrue(sell.waitForExistence(timeout:30));XCTAssertTrue(sell.label.contains("1 item stack"));sell.tap()
        let row=app.buttons.matching(NSPredicate(format:"label CONTAINS %@ AND label CONTAINS %@","Teensy","17")).firstMatch
        XCTAssertTrue(row.waitForExistence(timeout:5));row.tap()
        XCTAssertTrue(app.buttons["Sell"].isHittable)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Published-value item offered for sale with exact owned quantity";image.lifetime = .keepAlways;add(image)
    }

    func testShopSellSliderShowsProceeds() {
        app.launchArguments=["--hud-preview","--shop-preview","--shop-sell-preview"];app.launch()
        let slider=app.sliders["shop-sell-quantity"],detail=app.staticTexts["shop-detail"]
        XCTAssertTrue(slider.waitForExistence(timeout:30))
        XCTAssertTrue(detail.label.contains("You receive: 200"))
        XCTAssertFalse(app.buttons["+"].exists);XCTAssertFalse(app.buttons["−"].exists)
        slider.adjust(toNormalizedSliderPosition:1)
        XCTAssertEqual(app.staticTexts["shop-quantity"].label,"4 / 4")
        XCTAssertTrue(detail.label.contains("You receive: 800"))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Shop sell slider and total proceeds";shot.lifetime = .keepAlways;add(shot)
        slider.adjust(toNormalizedSliderPosition:0)
        XCTAssertEqual(app.staticTexts["shop-quantity"].label,"1 / 4")
        XCTAssertTrue(detail.label.contains("You receive: 200"))
        XCTAssertTrue(app.buttons["Sell"].isHittable)
    }

    func testShopSellCountMatchesOwnedStacks() {
        app.launchArguments=["--hud-preview","--shop-preview","--shop-empty-preview"];app.launch()
        let empty=app.buttons.matching(NSPredicate(format:"label == %@","Sell items\n0 item stacks to sell")).firstMatch
        XCTAssertTrue(empty.waitForExistence(timeout:30))
        let menu=XCTAttachment(screenshot:XCUIScreen.main.screenshot());menu.name="Shop with two accepted types but no owned sale stacks";menu.lifetime = .keepAlways;add(menu)
        empty.tap()
        XCTAssertTrue(app.buttons["You have no items this shop accepts."].waitForExistence(timeout:5))
        let noItems=XCTAttachment(screenshot:XCUIScreen.main.screenshot());noItems.name="Empty shop sale list agrees with menu count";noItems.lifetime = .keepAlways;add(noItems)
        app.terminate()
        app.launchArguments=["--hud-preview","--shop-preview"];app.launch()
        let owned=app.buttons.matching(NSPredicate(format:"label == %@","Sell items\n1 item stack to sell")).firstMatch
        XCTAssertTrue(owned.waitForExistence(timeout:30));owned.tap()
        XCTAssertTrue(app.buttons.matching(NSPredicate(format:"label CONTAINS %@","×4")).firstMatch.waitForExistence(timeout:5))
        let items=XCTAttachment(screenshot:XCUIScreen.main.screenshot());items.name="Owned shop sale stack retains art and quantity";items.lifetime = .keepAlways;add(items)
    }

    func testFramePipelineRetainsImagesAcrossMapAndLifecycle() {
        checkFramePipelineRetainedImages(profiling:false)
    }

    func testFrameProfileRetainsImagesAcrossMapAndLifecycle() {
        checkFramePipelineRetainedImages(profiling:true)
    }

    private func checkFramePipelineRetainedImages(profiling:Bool) {
        app.launchArguments=["--frame-pipeline-preview"]
        if profiling { app.launchArguments += ["--frame-profile","--profile-scenario","Effects"] }
        app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Frames "),evaluatedWith:world);waitForExpectations(timeout:30)
        let frame=world.frame
        app.buttons["hud-map"].tap()
        XCTAssertTrue(app.otherElements["map-grid"].waitForExistence(timeout:5))
        let map=XCTAttachment(screenshot:XCUIScreen.main.screenshot());map.name="Pooled world frames with textured map overlay";map.lifetime = .keepAlways;add(map)
        app.buttons["hud-map"].tap()
        let before=world.value as? String
        XCUIDevice.shared.press(.home);app.activate()
        expectation(for:NSPredicate { _,_ in
            world.frame==frame && world.value as? String != before && (world.value as? String ?? "").hasPrefix("Frames ")
        },evaluatedWith:app);waitForExpectations(timeout:15)
        let resumed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());resumed.name="Pooled frames continue after Home without stale images";resumed.lifetime = .keepAlways;add(resumed)
        app.buttons["Leave world"].tap()
        XCTAssertTrue(app.textFields["Username"].waitForExistence(timeout:15))
        XCTAssertEqual(app.state,.runningForeground)
    }

    func testP3CosmeticEquipmentAndCharm() {
        app.launchArguments=["--hud-preview","--equipment-preview","--cosmetic-preview"]
        app.launch()
        let paper=app.buttons["hud-paperdoll"]
        XCTAssertTrue(paper.waitForExistence(timeout:20));paper.tap()
        app.buttons["paperdoll-style"].tap()
        let wings=app.images["paperdoll-slot-CosmeticWings"]
        XCTAssertTrue(wings.waitForExistence(timeout:3));XCTAssertTrue(wings.isHittable)
        XCTAssertFalse(app.images["paperdoll-slot-Weapon"].exists,"Style replaces equipment slots")
        let style=XCTAttachment(screenshot:XCUIScreen.main.screenshot());style.name="P3 cosmetic equipment";style.lifetime = .keepAlways;add(style)
        let styleFrame=wings.frame
        app.buttons["paperdoll-style"].tap()
        XCTAssertTrue(app.images["paperdoll-slot-Weapon"].exists)
        XCTAssertFalse(wings.exists)
        app.buttons["paperdoll-style"].tap()
        XCTAssertEqual(wings.frame,styleFrame,"Style mode returns without changing board geometry")
        wings.doubleTap()
        XCTAssertTrue(wings.waitForExistence(timeout:3))
        let empty=NSPredicate(format:"label CONTAINS %@","Empty")
        expectation(for:empty,evaluatedWith:wings);waitForExpectations(timeout:5)
        app.terminate()
        app.launchArguments=["--hud-preview","--lucky-charm-preview"]
        app.launch()
        let search=app.textFields["lucky-charm-search"]
        XCTAssertTrue(search.waitForExistence(timeout:20))
        let charm=XCTAttachment(screenshot:XCUIScreen.main.screenshot());charm.name="P3 Lucky Charm configuration";charm.lifetime = .keepAlways;add(charm)
        search.tap();search.typeText("School")
        let keyboard=XCTAttachment(screenshot:XCUIScreen.main.screenshot());keyboard.name="P3 Lucky Charm item search keyboard";keyboard.lifetime = .keepAlways;add(keyboard)
        app.buttons["lucky-charm-item-1489"].tap()
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="P3 Lucky Charm charge review";review.lifetime = .keepAlways;add(review)
        app.buttons["lucky-charm-review-accept"].tap()
        XCTAssertTrue(app.staticTexts.containing(NSPredicate(format:"label CONTAINS %@","Selection updated.")).firstMatch.waitForExistence(timeout:5))
        app.buttons["Close Lucky Charm"].tap()
        XCTAssertFalse(search.exists)
    }

    func testP3AdministrativeChat() {
        app.launchArguments=["--hud-preview","--chat-preview","--admin-chat-preview"]
        app.launch()
        XCTAssertTrue(app.textViews["chat-history"].waitForExistence(timeout:25))
        let admin=app.buttons["chat-admin"]
        XCTAssertTrue(admin.waitForExistence(timeout:3));admin.tap()
        let composer=app.textFields["chat-message"]
        composer.tap();composer.typeText("Server briefing")
        app.buttons["chat-keyboard-done"].tap();app.buttons["chat-send"].tap()
        let log=app.textViews["chat-history"]
        expectation(for:NSPredicate(format:"value CONTAINS %@","Server briefing"),evaluatedWith:log);waitForExpectations(timeout:5)
        admin.press(forDuration:1)
        composer.tap();composer.typeText("$test Preview")
        app.buttons["chat-keyboard-done"].tap()
        let screenshot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());screenshot.name="P3 privileged administrative command draft";screenshot.lifetime = .keepAlways;add(screenshot)
    }

    func testPortraitOnlyHudAndPaperdoll() {
        XCUIDevice.shared.orientation = .portrait
        defer { XCUIDevice.shared.orientation = .portrait }
        app.launchArguments=["--hud-preview","--equipment-preview"]
        app.launch()
        let paperdollButton=app.buttons["hud-paperdoll"]
        XCTAssertTrue(paperdollButton.waitForExistence(timeout:20))
        let portraitFrame=app.windows.firstMatch.frame
        XCTAssertGreaterThan(portraitFrame.height,portraitFrame.width)
        XCUIDevice.shared.orientation = .landscapeLeft
        XCTAssertEqual(app.windows.firstMatch.frame,portraitFrame)
        XCTAssertTrue(paperdollButton.isHittable)
        let hud=XCTAttachment(screenshot:XCUIScreen.main.screenshot());hud.name="Portrait HUD with device sideways";hud.lifetime = .keepAlways;add(hud)
        paperdollButton.tap()
        XCUIDevice.shared.orientation = .landscapeRight
        XCTAssertEqual(app.windows.firstMatch.frame,portraitFrame)
        XCTAssertTrue(app.images["paperdoll-slot-Weapon"].isHittable)
        XCTAssertTrue(app.buttons["Close paperdoll"].isHittable)
        let panel=XCTAttachment(screenshot:XCUIScreen.main.screenshot());panel.name="Portrait Paperdoll with device sideways";panel.lifetime = .keepAlways;add(panel)
    }

    private func sendSessionPreviewToBackground() {
        let background = NSPredicate { _,_ in
            self.app.state == .runningBackground || self.app.state == .runningBackgroundSuspended
        }
        XCUIDevice.shared.press(.home)
        let first = XCTNSPredicateExpectation(predicate:background,object:app)
        if XCTWaiter.wait(for:[first],timeout:3) != .completed {
            // iOS27 can leave a Home event in the app switcher. A second Home
            // exits it; the real background assertion remains mandatory.
            XCUIDevice.shared.press(.home)
            expectation(for:background,evaluatedWith:app)
            waitForExpectations(timeout:10)
        }
    }

    func testSessionSurvivesBackgroundAllowanceExpiration() {
        app.launchArguments=["--hud-preview","--lifecycle-preview","--background-expiry-preview"]
        app.launch()
        let session=app.staticTexts["lifecycle-session"]
        XCTAssertTrue(session.waitForExistence(timeout:20))
        expectation(for:NSPredicate(format:"label CONTAINS %@","connected"),evaluatedWith:session)
        waitForExpectations(timeout:10)
        let identity=session.label.components(separatedBy:" · ").first
        for cycle in 1...2 {
            sendSessionPreviewToBackground()
            Thread.sleep(forTimeInterval:2)
            app.activate()
            XCTAssertTrue(session.waitForExistence(timeout:10))
            XCTAssertEqual(session.label.components(separatedBy:" · ").first,identity)
            expectation(for:NSPredicate(format:"label CONTAINS %@","grants \(cycle) · expired \(cycle)"),evaluatedWith:session)
            waitForExpectations(timeout:8)
        }
        app.buttons["Leave world"].tap()
        XCTAssertTrue(app.staticTexts["Offline session ended by Leave world."].waitForExistence(timeout:10))
        XCTAssertFalse(session.exists)
    }

    func testSessionSurvivesAppSwitching() {
        app.launchArguments=["--hud-preview","--lifecycle-preview"]
        app.launch()
        let session=app.staticTexts["lifecycle-session"]
        XCTAssertTrue(session.waitForExistence(timeout:20))
        let connected=NSPredicate(format:"label CONTAINS %@","connected")
        expectation(for:connected,evaluatedWith:session)
        waitForExpectations(timeout:10)
        let identity=session.label.components(separatedBy:" · ").first
        let initialReplies=Int(session.label.split(separator:" ").last ?? "0") ?? 0
        sendSessionPreviewToBackground()
        app.activate()
        XCTAssertTrue(session.waitForExistence(timeout:10))
        XCTAssertEqual(session.label.components(separatedBy:" · ").first,identity)
        expectation(for:NSPredicate { _,_ in
            (Int(session.label.split(separator:" ").last ?? "0") ?? 0)>initialReplies
        },evaluatedWith:session)
        waitForExpectations(timeout:8)
        let beforeSettings=Int(session.label.split(separator:" ").last ?? "0") ?? 0
        let settings=XCUIApplication(bundleIdentifier:"com.apple.Preferences")
        settings.activate()
        expectation(for:NSPredicate { _,_ in
            self.app.state == .runningBackground || self.app.state == .runningBackgroundSuspended
        },evaluatedWith:app)
        waitForExpectations(timeout:10)
        app.activate()
        XCTAssertTrue(session.exists)
        XCTAssertEqual(session.label.components(separatedBy:" · ").first,identity)
        expectation(for:NSPredicate { _,_ in
            (Int(session.label.split(separator:" ").last ?? "0") ?? 0)>beforeSettings
        },evaluatedWith:session)
        waitForExpectations(timeout:8)
        XCTAssertTrue(app.buttons["Attack"].isEnabled)
        let attacks=Int(app.buttons["Attack"].value as? String ?? "0") ?? 0
        app.buttons["Attack"].tap()
        XCTAssertGreaterThan(Int(app.buttons["Attack"].value as? String ?? "0") ?? 0,attacks)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Same offline game session after Home and Settings";image.lifetime = .keepAlways;add(image)
        app.buttons["Leave world"].tap()
        XCTAssertTrue(app.staticTexts["Offline session ended by Leave world."].waitForExistence(timeout:10))
        XCTAssertFalse(session.exists)
    }

    func testCutsceneViewing() {
        app.launchArguments=["--hud-preview","--cutscene-preview","--stats-preview"]
        app.launch()
        let caption=app.staticTexts["cutscene-caption"]
        XCTAssertTrue(caption.waitForExistence(timeout:20))
        XCTAssertTrue(caption.label.contains("Thanks all for coming."))
        XCTAssertFalse(app.buttons["Attack"].exists)
        XCTAssertFalse(app.buttons["Sit"].exists)
        XCTAssertFalse(app.buttons["hud-paperdoll"].exists)
        XCTAssertFalse(app.buttons["hud-bag"].exists)
        XCTAssertFalse(app.buttons["hud-stats"].exists)
        XCTAssertFalse(app.buttons["hud-players"].exists)
        XCTAssertFalse(app.buttons["hud-map"].exists)
        XCTAssertFalse(app.otherElements["hud-map-overview"].exists)
        XCTAssertFalse(app.buttons["hud-tnl"].exists)
        XCTAssertTrue(app.buttons["Leave world"].isHittable)
        let sceneHeight=app.images["game-world"].frame.height
        XCTAssertGreaterThan(sceneHeight,500)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Scene dialogue and actors";image.lifetime = .keepAlways;add(image)
        app.terminate()
        app.launchArguments=["--hud-preview","--cutscene-preview","--cutscene-complete-preview","--stats-preview"]
        app.launch()
        XCTAssertTrue(caption.waitForExistence(timeout:20))
        XCTAssertTrue(caption.label.contains("waiting for server"))
        XCTAssertTrue(app.buttons["Attack"].isEnabled)
        XCTAssertTrue(app.buttons["Sit"].isEnabled)
        XCTAssertTrue(app.buttons["hud-paperdoll"].isHittable)
        XCTAssertTrue(app.buttons["Leave world"].isHittable)
        XCTAssertLessThan(app.images["game-world"].frame.height,sceneHeight)
        let ended=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        ended.name="Scene ended and controls released";ended.lifetime = .keepAlways;add(ended)
    }

    func testCombatInterruptsCutscene() {
        app.launchArguments=["--hud-preview","--cutscene-preview","--cutscene-combat-preview"]
        app.launch()
        XCTAssertTrue(app.buttons["Attack"].waitForExistence(timeout:30))
        XCTAssertTrue(app.buttons["Attack"].isEnabled)
        XCTAssertTrue(app.buttons["Sit"].isEnabled)
        XCTAssertTrue(app.buttons["hud-paperdoll"].isHittable)
        XCTAssertFalse(app.staticTexts["cutscene-caption"].exists)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Combat interrupted scene and restored movement controls";image.lifetime = .keepAlways;add(image)
    }

    func testIllustratedItemDocumentReviewAndZoom() {
        app.launchArguments=["--hud-preview","--document-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30))
        item.tap();app.buttons["inventory-equip"].tap()
        XCTAssertTrue(app.buttons["document-review-accept"].isHittable)
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Illustrated guide explicit read review";review.lifetime = .keepAlways;add(review)
        app.buttons["document-review-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 3"))
        item.doubleTap();app.buttons["document-review-accept"].tap()
        let page=app.images["item-document-page"];XCTAssertTrue(page.waitForExistence(timeout:5));XCTAssertTrue(app.buttons["item-document-close"].isHittable)
        let opened=XCTAttachment(screenshot:XCUIScreen.main.screenshot());opened.name="Original berry handbook page in portrait document reader";opened.lifetime = .keepAlways;add(opened)
        app.scrollViews["item-document-scroll"].pinch(withScale:1.8,velocity:1)
        let zoomed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());zoomed.name="Illustrated guide zoom retains readable black ink";zoomed.lifetime = .keepAlways;add(zoomed)
        app.buttons["item-document-close"].tap();XCTAssertFalse(page.exists);XCTAssertTrue(item.label.contains("quantity 2"))
    }

    func testOutgoingPartyControlsAndLeave() {
        app.launchArguments=["--hud-preview","--party-controls-preview"];app.launch()
        XCTAssertTrue(app.buttons["Attack"].waitForExistence(timeout:30));app.buttons["Attack"].tap()
        let invite=app.buttons["player-party-invite"],join=app.buttons["player-party-join"]
        XCTAssertTrue(invite.isHittable);XCTAssertTrue(join.isHittable)
        XCTAssertGreaterThanOrEqual(join.frame.height,44)
        let options=XCTAttachment(screenshot:XCUIScreen.main.screenshot());options.name="Nearby player party actions with existing inspect and trade";options.lifetime = .keepAlways;add(options)
        join.tap();XCTAssertTrue(app.staticTexts["party-control-review-text"].label.contains("Visitor's party"))
        app.buttons["party-control-review-cancel"].tap();app.buttons["Attack"].tap();invite.tap()
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Outgoing invitation review";review.lifetime = .keepAlways;add(review)
        app.buttons["party-control-review-accept"].tap();app.buttons["hud-players"].tap();app.buttons["players-party-tab"].tap()
        XCTAssertTrue(app.staticTexts["party-member-1"].waitForExistence(timeout:5));XCTAssertEqual(app.staticTexts["party-member-1"].label,"Visitor")
        let members=XCTAttachment(screenshot:XCUIScreen.main.screenshot());members.name="Party members and explicit leave action";members.lifetime = .keepAlways;add(members)
        app.buttons["party-leave"].tap();XCTAssertTrue(app.buttons["party-control-review-accept"].isHittable)
        let leaving=XCTAttachment(screenshot:XCUIScreen.main.screenshot());leaving.name="Leave party confirmation";leaving.lifetime = .keepAlways;add(leaving)
        app.buttons["party-control-review-cancel"].tap();XCTAssertTrue(app.staticTexts["party-member-1"].exists)
        app.buttons["party-leave"].tap();app.buttons["party-control-review-accept"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Left party"),evaluatedWith:app.staticTexts["party-members-status"]);waitForExpectations(timeout:5)
        XCTAssertFalse(app.staticTexts["party-member-1"].exists);XCTAssertFalse(app.buttons["party-leave"].isEnabled)
    }

    func testPartyLeaderRemovalReview() {
        app.launchArguments=["--hud-preview","--party-controls-preview","--party-management-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-players"].waitForExistence(timeout:30))
        app.buttons["hud-players"].tap();app.buttons["players-party-tab"].tap()
        XCTAssertTrue(app.staticTexts["party-member-0"].label.contains("Leader"))
        XCTAssertFalse(app.buttons["party-remove-0"].isHittable)
        let remove=app.buttons["party-remove-2"]
        XCTAssertTrue(remove.isHittable);XCTAssertGreaterThanOrEqual(remove.frame.height,44)
        let roster=XCTAttachment(screenshot:XCUIScreen.main.screenshot());roster.name="Leader party list with separate remove and leave controls";roster.lifetime = .keepAlways;add(roster)
        remove.tap();XCTAssertTrue(app.staticTexts["party-control-review-text"].label.contains("Visitor"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Named party member removal requires explicit confirmation";review.lifetime = .keepAlways;add(review)
        app.buttons["party-control-review-cancel"].tap();XCTAssertTrue(app.staticTexts["party-member-1"].exists)
        remove.tap();app.buttons["party-control-review-accept"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Party member removed"),evaluatedWith:app.staticTexts["party-members-status"]);waitForExpectations(timeout:5)
        XCTAssertFalse(app.staticTexts["party-member-1"].exists);XCTAssertTrue(app.buttons["party-leave"].isEnabled)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed removal retains the leader and leave action";result.lifetime = .keepAlways;add(result)
    }

    func testPartyInvitationReviewAndJoin() {
        app.launchArguments=["--hud-preview","--party-invitation-preview"];app.launch()
        let accept=app.buttons["party-invitation-accept"],cancel=app.buttons["party-invitation-cancel"]
        XCTAssertTrue(accept.waitForExistence(timeout:30));XCTAssertEqual(accept.label,"Join party")
        XCTAssertTrue(app.staticTexts["party-invitation-text"].label.contains("Partyfriend invited you"))
        XCTAssertTrue(cancel.isHittable);XCTAssertGreaterThanOrEqual(accept.frame.height,44)
        let invitation=XCTAttachment(screenshot:XCUIScreen.main.screenshot());invitation.name="Party invitation with explicit join and cancel";invitation.lifetime = .keepAlways;add(invitation)
        cancel.tap();XCTAssertFalse(accept.exists);app.buttons["Attack"].tap();XCTAssertTrue(accept.waitForExistence(timeout:3));accept.tap()
        XCTAssertFalse(accept.exists);app.buttons["hud-chat"].tap();app.buttons["chat-party"].tap()
        let message=app.textFields["chat-message"];message.tap();message.typeText("Joined safely")
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:app.buttons["chat-send"]);waitForExpectations(timeout:5)
        app.buttons["chat-keyboard-done"].tap()
        let joined=XCTAttachment(screenshot:XCUIScreen.main.screenshot());joined.name="Joined party enables composer after confirmation";joined.lifetime = .keepAlways;add(joined)
    }
    func testPartyRequestToJoinReview() {
        app.launchArguments=["--hud-preview","--party-invitation-preview","--party-join-request-preview"];app.launch()
        let accept=app.buttons["party-invitation-accept"]
        XCTAssertTrue(accept.waitForExistence(timeout:30));XCTAssertEqual(accept.label,"Allow")
        XCTAssertTrue(app.staticTexts["party-invitation-text"].label.contains("wants to join your party"))
        let request=XCTAttachment(screenshot:XCUIScreen.main.screenshot());request.name="Request to join existing party requires permission";request.lifetime = .keepAlways;add(request)
        app.buttons["party-invitation-cancel"].tap();XCTAssertFalse(accept.exists)
    }

    func testItemLookupAndRangeCommands() {
        app.launchArguments=["--hud-preview","--chat-preview","--lookup-preview"];app.launch()
        let details=app.textViews["lookup-details"]
        XCTAssertTrue(details.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Preview Workshop"),evaluatedWith:details);waitForExpectations(timeout:5)
        XCTAssertTrue((details.value as? String ?? "").contains("Server details"))
        let first=XCTAttachment(screenshot:XCUIScreen.main.screenshot());first.name="Item lookup server details";first.lifetime = .keepAlways;add(first)
        let query=app.textFields["lookup-query"];query.tap();query.typeText(String(repeating:XCUIKeyboardKey.delete.rawValue,count:20)+"Ocean")
        app.buttons["lookup-search"].tap()
        XCTAssertTrue(app.buttons["lookup-item-1127"].waitForExistence(timeout:5))
        let list=XCTAttachment(screenshot:XCUIScreen.main.screenshot());list.name="Searchable item candidates";list.lifetime = .keepAlways;add(list)
        app.buttons["lookup-item-1127"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","Ocean Bow"),evaluatedWith:details);waitForExpectations(timeout:5)
        app.buttons["lookup-close"].tap()
        let message=app.textFields["chat-message"];XCTAssertTrue(message.waitForExistence(timeout:5));message.tap();message.typeText("#range")
        app.buttons["chat-keyboard-done"].tap();app.buttons["chat-send"].tap()
        XCTAssertTrue(details.waitForExistence(timeout:5));XCTAssertTrue((details.value as? String ?? "").contains("(23, 29)"))
        XCTAssertFalse(query.exists)
        let range=XCTAttachment(screenshot:XCUIScreen.main.screenshot());range.name="Range coordinate list";range.lifetime = .keepAlways;add(range)
        app.buttons["lookup-search"].tap();app.buttons["lookup-close"].tap()
        XCTAssertTrue(app.buttons["hud-chat"].exists)
    }

    func testPartyChatCompositionAndDrafts() {
        app.launchArguments=["--hud-preview","--chat-preview","--party-chat-preview"];app.launch()
        XCTAssertTrue(app.buttons["chat-party"].waitForExistence(timeout:30));let world=app.images["game-world"].frame
        for id in ["chat-local","chat-global","chat-whisper","chat-guild","chat-party"] { XCTAssertGreaterThanOrEqual(app.buttons[id].frame.width,44) }
        app.buttons["chat-party"].tap();let history=app.textViews["chat-history"],message=app.textFields["chat-message"]
        XCTAssertTrue((history.value as? String ?? "").contains("Partyfriend: Ready for the northern road?"))
        let group=XCTAttachment(screenshot:XCUIScreen.main.screenshot());group.name="Party chat alongside existing channels";group.lifetime = .keepAlways;add(group)
        message.tap();message.typeText("Hello party");XCTAssertTrue(app.buttons["chat-send"].isEnabled)
        XCTAssertLessThanOrEqual(app.buttons["chat-send"].frame.maxY,app.keyboards.firstMatch.frame.minY+1)
        let keyboard=XCTAttachment(screenshot:XCUIScreen.main.screenshot());keyboard.name="Party composer above keyboard";keyboard.lifetime = .keepAlways;add(keyboard)
        app.buttons["chat-send"].tap();expectation(for:NSPredicate(format:"value CONTAINS %@","sent: Hello party"),evaluatedWith:history);waitForExpectations(timeout:5)
        message.typeText("Unsent party note");app.buttons["chat-keyboard-done"].tap();app.buttons["chat-local"].tap()
        message.tap();message.typeText("Local note");app.buttons["chat-keyboard-done"].tap();app.buttons["chat-party"].tap()
        XCTAssertEqual(message.value as? String,"Unsent party note");XCTAssertEqual(app.images["game-world"].frame,world)
    }
    func testPartyChatWithoutMembership() {
        app.launchArguments=["--hud-preview","--chat-preview"];app.launch()
        XCTAssertTrue(app.buttons["chat-party"].waitForExistence(timeout:30));app.buttons["chat-party"].tap()
        XCTAssertTrue(app.staticTexts["chat-status"].label.contains("Join a party"))
        let message=app.textFields["chat-message"];message.tap();message.typeText("Keep this party draft")
        XCTAssertFalse(app.buttons["chat-send"].isEnabled);app.buttons["chat-keyboard-done"].tap()
        let unavailable=XCTAttachment(screenshot:XCUIScreen.main.screenshot());unavailable.name="Party draft retained without confirmed membership";unavailable.lifetime = .keepAlways;add(unavailable)
    }
    func testChatModerationAndAnnouncements() {
        app.launchArguments=["--hud-preview","--chat-preview","--chat-moderation-preview"];app.launch()
        let composer=app.textFields["chat-message"];XCTAssertTrue(composer.waitForExistence(timeout:30))
        XCTAssertTrue(app.staticTexts["chat-status"].label.contains("muted for 10 minutes"))
        composer.tap();composer.typeText("Keep this draft")
        XCTAssertFalse(app.buttons["chat-send"].isEnabled)
        app.buttons["chat-keyboard-done"].tap()
        XCTAssertTrue((app.textViews["chat-history"].value as? String ?? "").contains("Announcement: The market is open."))
        let muted=XCTAttachment(screenshot:XCUIScreen.main.screenshot());muted.name="Muted chat preserves draft and shows announcement";muted.lifetime = .keepAlways;add(muted)
        expectation(for:NSPredicate(format:"label CONTAINS %@","no longer muted"),evaluatedWith:app.staticTexts["chat-status"]);waitForExpectations(timeout:45)
        XCTAssertEqual(composer.value as? String,"Keep this draft");XCTAssertTrue(app.buttons["chat-send"].isEnabled)
        let released=XCTAttachment(screenshot:XCUIScreen.main.screenshot());released.name="Explicit unmute restores chat without sending draft";released.lifetime = .keepAlways;add(released)
    }
    func testChatChannelsAndKeyboard() {
        app.launchArguments=["--hud-preview","--chat-preview"];app.launch()
        let message=app.textFields["chat-message"]
        XCTAssertTrue(message.waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        let log=app.textViews["chat-history"]
        XCTAssertTrue((log.value as? String ?? "").contains("Hello! Welcome to Aeven."))
        let before=XCTAttachment(screenshot:XCUIScreen.main.screenshot());before.name="Local chat log and composer";before.lifetime = .keepAlways;add(before)
        message.tap()
        let focused=XCTAttachment(screenshot:XCUIScreen.main.screenshot());focused.name="Chat focus after composer tap";focused.lifetime = .keepAlways;add(focused)
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout:10),"Tapping the composer must present the keyboard")
        message.typeText("Hello Aeven")
        XCTAssertEqual(app.images["game-world"].frame,world)
        XCTAssertTrue(app.buttons["chat-send"].isHittable)
        XCTAssertFalse(app.buttons["Attack"].isHittable)
        XCTAssertLessThanOrEqual(message.frame.maxY,app.keyboards.firstMatch.frame.minY+1)
        let keyboard=XCTAttachment(screenshot:XCUIScreen.main.screenshot());keyboard.name="Chat above keyboard with stable world";keyboard.lifetime = .keepAlways;add(keyboard)
        app.buttons["chat-send"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","sent: Hello Aeven"),evaluatedWith:log);waitForExpectations(timeout:5)
        XCTAssertEqual(message.value as? String,"Message")
        app.buttons["chat-keyboard-done"].tap()
        app.buttons["chat-whisper"].tap()
        let recipient=app.textFields["chat-recipient"]
        recipient.tap();recipient.typeText("Missing")
        let recipientReady=XCTAttachment(screenshot:XCUIScreen.main.screenshot());recipientReady.name="Whisper composer after recipient keyboard layout";recipientReady.lifetime = .keepAlways;add(recipientReady)
        print("Whisper geometry: composer \(message.frame), accessory \(app.buttons["chat-keyboard-done"].frame), keyboard \(app.keyboards.firstMatch.frame)")
        expectation(for:NSPredicate { _,_ in message.isHittable },evaluatedWith:message);waitForExpectations(timeout:5)
        XCTAssertLessThanOrEqual(message.frame.maxY,app.buttons["chat-keyboard-done"].frame.minY+1,"Whisper composer must clear the keyboard accessory")
        message.tap();message.typeText("Are you there?")
        let whisper=XCTAttachment(screenshot:XCUIScreen.main.screenshot());whisper.name="Whisper recipient and keyboard composer";whisper.lifetime = .keepAlways;add(whisper)
        app.buttons["chat-send"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","was not found"),evaluatedWith:app.staticTexts["chat-status"]);waitForExpectations(timeout:5)
        XCTAssertTrue((log.value as? String ?? "").contains("Missing was not found."))
        app.buttons["chat-keyboard-done"].tap();app.buttons["chat-guild"].tap()
        XCTAssertTrue((log.value as? String ?? "").contains("Anyone going to Snowlandia?"))
        message.tap();message.typeText("Draft stays here")
        XCUIDevice.shared.press(.home);app.activate()
        // Foreground activation can return while iOS is still scaling the app
        // out of its switcher card; compare layout after that system animation.
        expectation(for:NSPredicate { _,_ in self.app.images["game-world"].frame == world },evaluatedWith:app)
        waitForExpectations(timeout:5)
        XCTAssertFalse(app.keyboards.firstMatch.exists)
        XCTAssertEqual(message.value as? String,"Draft stays here")
        XCTAssertEqual(app.images["game-world"].frame,world)
        app.buttons["chat-local"].tap();XCTAssertEqual(message.value as? String,"Message")
        app.buttons["chat-guild"].tap();XCTAssertEqual(message.value as? String,"Draft stays here")
        let guild=XCTAttachment(screenshot:XCUIScreen.main.screenshot());guild.name="Guild log after app interruption";guild.lifetime = .keepAlways;add(guild)
        app.buttons["hud-bag"].tap();XCTAssertFalse(app.keyboards.firstMatch.exists)
    }

    func testCompactChatKeepsCharacterAndSpeechVisible() {
        app.launchArguments=["--hud-preview","--chat-preview","--speech-preview"];app.launch()
        let message=app.textFields["chat-message"]
        XCTAssertTrue(message.waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        let chat=app.otherElements["chat-panel"]
        XCTAssertGreaterThan(chat.frame.minY,world.midY+8)
        XCTAssertFalse(app.buttons["Attack"].isHittable)
        XCTAssertFalse(app.buttons["Move southeast"].isHittable)
        XCTAssertTrue(app.buttons["hud-more"].isHittable)
        XCTAssertTrue(app.buttons["hud-map"].isHittable)
        let idle=XCTAttachment(screenshot:XCUIScreen.main.screenshot());idle.name="Compact chat leaves the character visible and tucks away gameplay controls";idle.lifetime = .keepAlways;add(idle)
        message.tap()
        let keyboardReady=XCTNSPredicateExpectation(predicate:NSPredicate { _,_ in
            let key=self.app.keyboards.keys["h"]
            return key.exists && key.isHittable && key.frame.maxY<=self.app.frame.maxY
        },object:app)
        let keyboardResult=XCTWaiter.wait(for:[keyboardReady],timeout:15)
        if keyboardResult != .completed {
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Software keyboard visibility failure";image.lifetime = .keepAlways;add(image)
            let tree=XCTAttachment(string:app.debugDescription);tree.name="Synthetic chat keyboard accessibility state";tree.lifetime = .keepAlways;add(tree)
        }
        XCTAssertEqual(keyboardResult,.completed,"Expected a visible software keyboard; see screenshot and accessibility attachments.")
        // Real software-key taps avoid XCTest's hardware typing mode changing
        // the keyboard configuration while the screenshot is being checked.
        app.keyboards.keys["h"].tap();app.keyboards.keys["i"].tap()
        XCTAssertEqual(app.images["game-world"].frame,world)
        XCTAssertGreaterThan(chat.frame.minY,world.midY+8)
        XCTAssertTrue(app.buttons["chat-send"].isHittable)
        app.buttons["chat-send"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","sent: hi"),evaluatedWith:app.textViews["chat-history"]);waitForExpectations(timeout:8)
        expectation(for:NSPredicate(format:"value MATCHES %@",".*speech [1-9][0-9]*.*"),evaluatedWith:app.images["game-world"]);waitForExpectations(timeout:5)
        expectation(for:NSPredicate { _,_ in
            guard self.app.keyboards.firstMatch.exists else {return false}
            let keyboard=self.app.keyboards.firstMatch.frame
            return keyboard.minY < self.app.frame.height-200 && message.frame.maxY <= keyboard.minY+1
        },evaluatedWith:app);waitForExpectations(timeout:8)
        XCTAssertEqual(chat.value as? String,"History bottom gap 0","The compact log must retain the newest message after resizing.")
        let typing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());typing.name="Character and own speech remain above compact chat and keyboard";typing.lifetime = .keepAlways;add(typing)
        app.buttons["chat-keyboard-done"].tap()
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
        XCTAssertTrue(app.buttons["hud-more"].isHittable)
        XCTAssertTrue(app.buttons["hud-map"].isHittable)
        app.buttons["hud-bag"].tap()
        XCTAssertTrue(app.buttons["Attack"].isHittable)
        XCTAssertTrue(app.buttons["Move southeast"].isHittable)
        XCTAssertEqual(app.images["game-world"].frame,world)
    }

    func testLeavingWorldWhileChatFocusedDoesNotCrash() {
        app.launchArguments=["--hud-preview","--chat-preview"];app.launch()
        let message=app.textFields["chat-message"]
        XCTAssertTrue(message.waitForExistence(timeout:30))
        message.tap();message.typeText("Unsent draft")
        app.buttons["Leave world"].tap()
        XCTAssertTrue(app.textFields["Username"].waitForExistence(timeout:10))
        XCTAssertEqual(app.state,.runningForeground)
        XCTAssertFalse(app.textFields["chat-message"].exists)
    }

    func testSeatedMovementExplainsStandAction() {
        app.launchArguments=["--hud-preview"];app.launch()
        XCTAssertTrue(app.buttons["Sit"].waitForExistence(timeout:30))
        app.buttons["Sit"].tap()
        XCTAssertTrue(app.buttons["Stand"].waitForExistence(timeout:8))
        app.buttons["Move southeast"].press(forDuration:0.3)
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("Stand up to move"))
        app.buttons["Stand"].tap()
        XCTAssertTrue(app.buttons["Sit"].waitForExistence(timeout:8))
        let before=Int(app.buttons["Move southeast"].value as? String ?? "0") ?? 0
        app.buttons["Move southeast"].press(forDuration:0.5)
        XCTAssertGreaterThan(Int(app.buttons["Move southeast"].value as? String ?? "0") ?? 0,before)
    }

    func testGlobalChatHistoryAndDrafts() {
        app.launchArguments=["--hud-preview","--chat-preview"];app.launch()
        let global=app.buttons["chat-global"]
        XCTAssertTrue(global.waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        for id in ["chat-local","chat-global","chat-whisper","chat-guild"] {
            XCTAssertGreaterThanOrEqual(app.buttons[id].frame.width,44)
            XCTAssertGreaterThanOrEqual(app.buttons[id].frame.height,44)
        }
        global.tap()
        let log=app.textViews["chat-history"]
        expectation(for:NSPredicate(format:"value CONTAINS %@","Anyone exploring the ice caves?"),evaluatedWith:log)
        waitForExpectations(timeout:10)
        XCTAssertFalse((log.value as? String ?? "").contains("Hello! Welcome to Aeven."))
        let history=XCTAttachment(screenshot:XCUIScreen.main.screenshot());history.name="Global chat recent messages";history.lifetime = .keepAlways;add(history)
        let message=app.textFields["chat-message"]
        message.tap();message.typeText("Global draft")
        XCTAssertEqual(app.images["game-world"].frame,world)
        XCTAssertTrue(app.buttons["chat-send"].isHittable)
        let keyboard=XCTAttachment(screenshot:XCUIScreen.main.screenshot());keyboard.name="Global chat keyboard and controls";keyboard.lifetime = .keepAlways;add(keyboard)
        app.buttons["chat-keyboard-done"].tap();app.buttons["chat-local"].tap()
        XCTAssertEqual(message.value as? String,"Message")
        XCTAssertFalse((log.value as? String ?? "").contains("Global draft"))
        global.tap();XCTAssertEqual(message.value as? String,"Global draft")
        app.buttons["chat-send"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","sent: Global draft"),evaluatedWith:log)
        waitForExpectations(timeout:10)
        XCTAssertEqual(message.value as? String,"Message")
        XCTAssertEqual(app.images["game-world"].frame,world)
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Global outgoing message and history";sent.lifetime = .keepAlways;add(sent)
    }

    func testOrdinaryWorldEffectsKeepControlsAvailable() {
        app.launchArguments=["--hud-preview","--world-effect-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","world effect 3 · age 0 · scene audio 1"),evaluatedWith:world);waitForExpectations(timeout:8)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
        XCTAssertFalse(app.staticTexts["cutscene-caption"].exists)
        let normal=XCTAttachment(screenshot:XCUIScreen.main.screenshot());normal.name="Ordinary original warp effect preserves interactive HUD";normal.lifetime = .keepAlways;add(normal)
        let frame=world.frame;app.buttons["hud-bag"].tap()
        XCTAssertEqual(world.frame,frame)
        let drawer=XCTAttachment(screenshot:XCUIScreen.main.screenshot());drawer.name="Inventory opens during ordinary effect without camera shift";drawer.lifetime = .keepAlways;add(drawer)
    }
    func testOriginalLocalizedSceneEffects() {
        for (flag,id,age) in [("",3,0),("--scene-effect-later",3,400),("--scene-effect-falling",21,0),("--scene-effect-lighten",53,0)] {
            app.terminate();app.launchArguments=["--hud-preview","--scene-effect-preview"]
            if !flag.isEmpty { app.launchArguments.append(flag) };app.launch()
            let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
            expectation(for:NSPredicate(format:"value CONTAINS %@","scene effect \(id) · age \(age) · scene audio 1"),evaluatedWith:world);waitForExpectations(timeout:8)
            XCTAssertFalse(app.buttons["hud-bag"].isHittable)
            XCTAssertTrue(app.staticTexts["cutscene-caption"].exists)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Original localized effect \(id) frame age \(age)";shot.lifetime = .keepAlways;add(shot)
        }
    }
    func testSceneLocalItemPresentation() {
        app.launchArguments=["--hud-preview","--scene-item-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","scene items 1 · ground items 0"),evaluatedWith:world);waitForExpectations(timeout:8)
        expectation(for:NSPredicate(format:"value CONTAINS %@","scene audio 1"),evaluatedWith:world);waitForExpectations(timeout:8)
        XCTAssertFalse(app.buttons["hud-bag"].isHittable)
        XCTAssertTrue(app.staticTexts["cutscene-caption"].exists)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Original scripted item is a scene prop with cutscene HUD isolation";shot.lifetime = .keepAlways;add(shot)
    }
    func testOriginalSceneSoundPlayback() {
        app.launchArguments=["--hud-preview","--scene-sound-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value == %@","Scene sounds started 2"),evaluatedWith:world);waitForExpectations(timeout:10)
        XCUIDevice.shared.press(.home);app.activate()
        XCTAssertEqual(world.value as? String,"Scene sounds started 2")
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value == %@","Scene sounds started 4"),evaluatedWith:world);waitForExpectations(timeout:10)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testGuideChatPermissionAndSend() {
        app.launchArguments=["--hud-preview","--chat-preview"];app.launch()
        XCTAssertTrue(app.textViews["chat-history"].waitForExistence(timeout:30))
        XCTAssertFalse(app.buttons["chat-guides"].exists)
        let ordinary=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ordinary.name="Ordinary chat retains five channels without Guide access";ordinary.lifetime = .keepAlways;add(ordinary)
        app.terminate();app.launchArguments=["--hud-preview","--chat-preview","--guide-chat-preview"];app.launch()
        let tab=app.buttons["chat-guides"];XCTAssertTrue(tab.waitForExistence(timeout:30));tab.tap()
        let composer=app.textFields["chat-message"];composer.tap();composer.typeText("Meet by the northern airship.")
        app.buttons["chat-keyboard-done"].tap()
        let draft=XCTAttachment(screenshot:XCUIScreen.main.screenshot());draft.name="Permission-gated private Shadow Guide composer";draft.lifetime = .keepAlways;add(draft)
        app.buttons["chat-local"].tap();XCTAssertEqual(composer.value as? String,"Message")
        tab.tap();XCTAssertEqual(composer.value as? String,"Meet by the northern airship.")
        app.buttons["chat-send"].tap()
        let log=app.textViews["chat-history"]
        expectation(for:NSPredicate(format:"value CONTAINS %@","sent: Meet by the northern airship."),evaluatedWith:log);waitForExpectations(timeout:8)
        XCTAssertEqual(composer.value as? String,"Message to guides")
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Guide channel send feedback and six-channel spacing";sent.lifetime = .keepAlways;add(sent)
        app.buttons["chat-local"].tap()
        XCTAssertFalse((log.value as? String ?? "").contains("Meet by the northern airship."))
    }
    func testIncomingSkillChantBalloon() {
        app.launchArguments=["--hud-preview","--speech-preview","--skill-chant-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","speech 2"),evaluatedWith:world);waitForExpectations(timeout:5)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Incoming skill preparation uses original catalog chant and shared balloon";shot.lifetime = .keepAlways;add(shot)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testNpcAndPlayerSpeechBalloons() {
        app.launchArguments=["--hud-preview","--npc-speech-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","players 1 · NPCs 1"),evaluatedWith:world);waitForExpectations(timeout:10)
        let both=XCTAttachment(screenshot:XCUIScreen.main.screenshot());both.name="NPC and player balloons with matching instance IDs";both.lifetime = .keepAlways;add(both)
        world.pinch(withScale:0.75,velocity:-1)
        app.buttons["Attack"].tap()
        XCTAssertTrue((world.value as? String ?? "").contains("NPCs 1"))
        let zoom=XCTAttachment(screenshot:XCUIScreen.main.screenshot());zoom.name="NPC speech remains crisp at reduced map scale";zoom.lifetime = .keepAlways;add(zoom)
    }
    func testWorldSpeechBalloons() {
        app.launchArguments=["--hud-preview","--speech-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","speech 2"),evaluatedWith:world);waitForExpectations(timeout:5)
        let frame=world.frame
        let builds=(world.value as? String ?? "").components(separatedBy:"balloon builds ").last ?? ""
        let visible=XCTAttachment(screenshot:XCUIScreen.main.screenshot());visible.name="Local speech above original character sprites";visible.lifetime = .keepAlways;add(visible)
        world.pinch(withScale:0.4,velocity:-1)
        XCTAssertTrue((world.value as? String ?? "").hasSuffix("balloon builds "+builds),"Zooming rebuilt cached speech artwork")
        app.buttons["Attack"].tap()
        XCTAssertEqual(world.frame,frame)
        let small=XCTAttachment(screenshot:XCUIScreen.main.screenshot());small.name="Speech at reduced world zoom";small.lifetime = .keepAlways;add(small)
        world.pinch(withScale:5,velocity:1)
        app.buttons["Attack"].tap()
        XCTAssertEqual(world.frame,frame)
        let large=XCTAttachment(screenshot:XCUIScreen.main.screenshot());large.name="Speech at increased world zoom";large.lifetime = .keepAlways;add(large)
        expectation(for:NSPredicate(format:"value CONTAINS %@","speech 0"),evaluatedWith:world);waitForExpectations(timeout:15)
        let expired=XCTAttachment(screenshot:XCUIScreen.main.screenshot());expired.name="Speech expires while gameplay controls remain";expired.lifetime = .keepAlways;add(expired)
        XCTAssertTrue(app.buttons["Attack"].isHittable)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }

    func testGlobalChatEmptyAndUnavailableHistory() {
        for (flag,text) in [("--global-chat-empty-preview","No recent global messages."),("--global-chat-failure-preview","Recent messages unavailable.")] {
            app.launchArguments=["--hud-preview","--chat-preview",flag];app.launch()
            XCTAssertTrue(app.buttons["chat-global"].waitForExistence(timeout:30));app.buttons["chat-global"].tap()
            expectation(for:NSPredicate(format:"label CONTAINS %@",text),evaluatedWith:app.staticTexts["chat-status"])
            waitForExpectations(timeout:15)
            XCTAssertTrue(app.textFields["chat-message"].isHittable)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name=text;shot.lifetime = .keepAlways;add(shot)
            app.terminate()
        }
    }

    func testSkillTrainerLearning() {
        app.launchArguments=["--hud-preview","--skill-trainer-preview"];app.launch()
        XCTAssertTrue(app.otherElements["skill-trainer"].waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        XCTAssertTrue(app.staticTexts["trainer-balance"].label.contains("250"))
        let first=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@","trainer-skill-")).firstMatch
        let skillID=first.identifier.replacingOccurrences(of:"trainer-skill-",with:"")
        first.tap()
        XCTAssertTrue(app.staticTexts["trainer-details"].label.contains("100 Eons"))
        app.buttons["trainer-review"].tap()
        XCTAssertEqual(app.buttons["trainer-review"].label,"Learn")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Trainer learning and Eons cost review";review.lifetime = .keepAlways;add(review)
        app.buttons["trainer-back"].tap();XCTAssertEqual(app.buttons["trainer-review"].label,"Review")
        XCTAssertTrue(app.staticTexts["trainer-balance"].label.contains("250"))
        app.buttons["trainer-review"].tap();app.buttons["trainer-review"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","150"),evaluatedWith:app.staticTexts["trainer-balance"]);waitForExpectations(timeout:10)
        XCTAssertFalse(app.buttons["trainer-skill-"+skillID].exists)
        let learned=XCTAttachment(screenshot:XCUIScreen.main.screenshot());learned.name="Trainer confirmed learning and remaining Eons";learned.lifetime = .keepAlways;add(learned)
        app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@","trainer-skill-")).firstMatch.tap()
        XCTAssertFalse(app.buttons["trainer-review"].isEnabled)
        XCTAssertTrue(app.staticTexts["trainer-status"].label.contains("Not enough Eons"))
        app.buttons["trainer-close"].tap();app.buttons["hud-skills"].tap()
        XCTAssertTrue(app.staticTexts["skill-name-"+skillID].waitForExistence(timeout:15))
        XCTAssertEqual(app.images["game-world"].frame,world)
        let roster=XCTAttachment(screenshot:XCUIScreen.main.screenshot());roster.name="Learned skill in the known skills drawer";roster.lifetime = .keepAlways;add(roster)
        app.buttons["hud-stats"].tap()
        XCTAssertTrue(app.staticTexts["stat-skill points"].label.contains("14"))
    }
    func testCurrentShootingWeaponPoses() {
        app.launchArguments=["--hud-preview","--shooting-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30));world.pinch(withScale:1.8,velocity:2)
        for name in ["Aeven Small Bow","Bb Gun","Lasergun","Violin"] {
            let shown=NSPredicate(format:"value CONTAINS %@","shooting pose · "+name)
            expectation(for:shown,evaluatedWith:world);waitForExpectations(timeout:10)
            let front=XCTAttachment(screenshot:XCUIScreen.main.screenshot());front.name=name+" current shooting pose front";front.lifetime = .keepAlways;add(front)
            app.buttons["Move northwest"].tap()
            let rear=XCTAttachment(screenshot:XCUIScreen.main.screenshot());rear.name=name+" current shooting pose rear";rear.lifetime = .keepAlways;add(rear)
            app.buttons["Move southeast"].tap()
            app.buttons["Attack"].tap()
        }
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testLasergunStandingArtwork() {
        app.launchArguments=["--hud-preview","--lasergun-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30));world.pinch(withScale:1.8,velocity:2)
        let front=XCTAttachment(screenshot:XCUIScreen.main.screenshot());front.name="Female Lasergun front standing";front.lifetime = .keepAlways;add(front)
        app.buttons["Move northwest"].tap()
        let rear=XCTAttachment(screenshot:XCUIScreen.main.screenshot());rear.name="Female Lasergun rear standing";rear.lifetime = .keepAlways;add(rear)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testQuestTextSubstitutions() {
        app.launchArguments=["--hud-preview","--quest-journal-preview","--quest-text-preview"];app.launch()
        let objective=app.staticTexts["quest-objective-46"]
        XCTAssertTrue(objective.waitForExistence(timeout:30))
        XCTAssertTrue(objective.label.contains("Preview, defeat 10"))
        XCTAssertTrue(objective.label.contains("Magician"))
        XCTAssertFalse(objective.label.contains("%"))
        app.scrollViews["quest-journal"].swipeUp()
        let journal=XCTAttachment(screenshot:XCUIScreen.main.screenshot());journal.name="Quest objectives with NPC and character substitutions";journal.lifetime = .keepAlways;add(journal)
    }
    func testQuestExitConfirmation() {
        app.launchArguments=["--hud-preview","--quest-exit-preview"];app.launch()
        XCTAssertTrue(app.otherElements["world-confirmation"].waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        XCTAssertTrue(app.staticTexts["world-confirmation-text"].label.contains("abort your current quest"))
        XCTAssertTrue(app.buttons["world-confirmation-cancel"].isHittable)
        let prompt=XCTAttachment(screenshot:XCUIScreen.main.screenshot());prompt.name="Quest abort and exit confirmation";prompt.lifetime = .keepAlways;add(prompt)
        app.buttons["world-confirmation-cancel"].tap()
        XCTAssertFalse(app.otherElements["world-confirmation"].exists)
        XCTAssertEqual(app.images["game-world"].frame,world)
        app.terminate();app.launch()
        XCTAssertTrue(app.buttons["world-confirmation-accept"].waitForExistence(timeout:30))
        app.buttons["world-confirmation-accept"].tap()
        XCTAssertFalse(app.otherElements["world-confirmation"].exists)
        XCTAssertTrue(app.buttons["Attack"].isHittable)
    }
    func testNoticeBoardReading() {
        app.launchArguments=["--hud-preview","--board-preview"];app.launch()
        XCTAssertTrue(app.otherElements["notice-board"].waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        let listing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());listing.name="Notice board list";listing.lifetime = .keepAlways;add(listing)
        app.buttons["board-post-11"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Welcome to Aeven"),evaluatedWith:app.staticTexts["board-post-text"]);waitForExpectations(timeout:8)
        let post=XCTAttachment(screenshot:XCUIScreen.main.screenshot());post.name="Notice board post";post.lifetime = .keepAlways;add(post)
        app.buttons["board-back"].tap();XCTAssertTrue(app.buttons["board-post-11"].isHittable)
        app.buttons["board-close"].tap();XCTAssertFalse(app.otherElements["notice-board"].exists)
        XCTAssertEqual(app.images["game-world"].frame,world)
    }
    func testOnlineAndNearbyPlayerLists() {
        app.launchArguments=["--hud-preview","--online-players-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-players"].waitForExistence(timeout:30));let world=app.images["game-world"].frame
        app.buttons["hud-players"].tap();XCTAssertTrue(app.buttons["nearby-player-2"].waitForExistence(timeout:10))
        app.buttons["players-online-tab"].tap()
        let name=app.staticTexts["online-player-2"];XCTAssertTrue(name.waitForExistence(timeout:10));XCTAssertTrue(name.label.contains("Faraway"))
        XCTAssertTrue(app.staticTexts["online-players-status"].label.contains("3 players online"))
        XCTAssertFalse(app.buttons["nearby-player-2"].isHittable)
        let online=XCTAttachment(screenshot:XCUIScreen.main.screenshot());online.name="Server-wide online roster separate from nearby actors";online.lifetime = .keepAlways;add(online)
        app.buttons["players-nearby-tab"].tap();XCTAssertTrue(app.buttons["nearby-player-2"].isHittable)
        let nearby=XCTAttachment(screenshot:XCUIScreen.main.screenshot());nearby.name="Nearby players retain paperdoll actions";nearby.lifetime = .keepAlways;add(nearby)
        app.buttons["players-online-tab"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","No players reported"),evaluatedWith:app.staticTexts["online-players-status"]);waitForExpectations(timeout:10)
        XCTAssertFalse(app.staticTexts["online-player-0"].exists);XCTAssertEqual(app.images["game-world"].frame,world)
        app.buttons["online-players-refresh"].tap();XCTAssertTrue(app.staticTexts["online-player-0"].waitForExistence(timeout:10))
    }
    func testBoardModerationReview() {
        app.launchArguments=["--hud-preview","--board-preview","--board-moderation-preview"];app.launch()
        XCTAssertTrue(app.buttons["board-post-11"].waitForExistence(timeout:30));app.buttons["board-post-11"].tap()
        let remove=app.buttons["board-delete"];XCTAssertTrue(remove.waitForExistence(timeout:10))
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:remove);waitForExpectations(timeout:5);remove.tap()
        XCTAssertEqual(remove.label,"Delete notice");XCTAssertTrue(app.staticTexts["board-post-text"].label.contains("removes it from the public board"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Moderator deletion review";review.lifetime = .keepAlways;add(review)
        app.buttons["board-back"].tap();XCTAssertEqual(remove.label,"Delete");remove.tap();remove.tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Notice deleted"),evaluatedWith:app.staticTexts["board-status"]);waitForExpectations(timeout:10)
        XCTAssertFalse(app.buttons["board-post-11"].exists);XCTAssertTrue(app.buttons["board-post-12"].isHittable)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed synthetic moderator deletion";result.lifetime = .keepAlways;add(result)
    }
    func testBoardCompositionAndReview() {
        app.launchArguments=["--hud-preview","--board-preview"];app.launch()
        let write=app.buttons["board-write"];XCTAssertTrue(write.waitForExistence(timeout:30));write.tap()
        let subject=app.textFields["board-subject"],body=app.textViews["board-body"]
        subject.tap();subject.typeText("Test subject");body.tap();body.typeText("First line\nSecond line")
        XCTAssertLessThanOrEqual(app.buttons["board-compose-confirm"].frame.maxY,app.keyboards.firstMatch.frame.minY+1)
        let typing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());typing.name="Notice composition above keyboard";typing.lifetime = .keepAlways;add(typing)
        app.buttons["board-compose-confirm"].tap();XCTAssertEqual(app.buttons["board-compose-confirm"].label,"Post")
        XCTAssertTrue((body.value as? String ?? "").contains("Test subject"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Public notice explicit review";review.lifetime = .keepAlways;add(review)
        app.buttons["board-compose-cancel"].tap();XCTAssertEqual(subject.value as? String,"Test subject")
        app.buttons["board-compose-cancel"].tap();XCTAssertFalse(app.buttons["board-post-13"].exists)
        write.tap();subject.tap();subject.typeText("Test subject");body.tap();body.typeText("First line\nSecond line")
        app.buttons["board-compose-confirm"].tap();app.buttons["board-compose-confirm"].tap()
        XCTAssertTrue(app.buttons["board-post-13"].waitForExistence(timeout:10));XCTAssertTrue(app.staticTexts["board-status"].label.contains("Notice posted"))
        let posted=XCTAttachment(screenshot:XCUIScreen.main.screenshot());posted.name="Confirmed synthetic notice in board list";posted.lifetime = .keepAlways;add(posted)
        app.buttons["board-post-13"].tap();XCTAssertTrue(app.staticTexts["board-post-text"].waitForExistence(timeout:5))
        XCTAssertTrue(app.staticTexts["board-post-text"].label.contains("Second line"))
    }
    func testTitleItemInputAndReview() { verifyTextItem(love:false) }
    func testLoveItemRecipientAndReview() { verifyTextItem(love:true) }
    private func verifyTextItem(love:Bool) {
        app.launchArguments=["--hud-preview","--text-item-preview"]+(love ? ["--love-item-preview"] : []);app.launch()
        XCTAssertTrue(app.buttons["inventory-item-0"].waitForExistence(timeout:30))
        app.buttons["inventory-item-0"].tap();app.buttons["inventory-equip"].tap()
        let input=app.textFields["text-item-input"];XCTAssertTrue(input.waitForExistence(timeout:10))
        XCTAssertFalse(app.buttons["text-item-confirm"].isEnabled)
        input.tap();input.typeText(love ? "Previewpal" : "Test Title")
        XCTAssertFalse(app.buttons["Attack"].isHittable)
        XCTAssertLessThanOrEqual(app.buttons["text-item-confirm"].frame.maxY,app.keyboards.firstMatch.frame.minY+1)
        let typing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());typing.name=love ? "Love item recipient above keyboard" : "Title input above keyboard";typing.lifetime = .keepAlways;add(typing)
        app.buttons["text-item-confirm"].tap()
        XCTAssertTrue(app.staticTexts["text-item-review"].label.contains("consumes one"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name=love ? "Love item explicit consumption review" : "Title item explicit consumption review";review.lifetime = .keepAlways;add(review)
        app.buttons["text-item-cancel"].tap();XCTAssertEqual(input.value as? String,love ? "Previewpal" : "Test Title")
        app.buttons["text-item-cancel"].tap();XCTAssertFalse(app.otherElements["text-item"].exists)
        XCTAssertTrue(app.images["game-world"].label.contains("Items 3"))
        app.buttons["inventory-equip"].tap();input.tap();input.typeText(love ? "Previewpal" : "Test Title")
        app.buttons["text-item-confirm"].tap();app.buttons["text-item-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Items 2"),evaluatedWith:app.images["game-world"]);waitForExpectations(timeout:10)
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains(love ? "Message delivered" : "Title changed"))
    }
    func testQuestAvailabilityMarker() {
        app.launchArguments=["--hud-preview","--quest-marker-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30));XCTAssertTrue(world.value.debugDescription.contains("quest marker available"))
        let available=XCTAttachment(screenshot:XCUIScreen.main.screenshot());available.name="Available quest overhead marker";available.lifetime = .keepAlways;add(available)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","quest marker hidden · stage 1"),evaluatedWith:world);waitForExpectations(timeout:10)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","quest marker hidden · stage 2"),evaluatedWith:world);waitForExpectations(timeout:10)
        let completed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());completed.name="Completed quest marker removed";completed.lifetime = .keepAlways;add(completed)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","quest marker hidden · stage 3"),evaluatedWith:world);waitForExpectations(timeout:10)
        let limited=XCTAttachment(screenshot:XCUIScreen.main.screenshot());limited.name="Repeat-limited quest marker removed";limited.lifetime = .keepAlways;add(limited)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","quest marker available · stage 0"),evaluatedWith:world);waitForExpectations(timeout:10)
    }
    func testBankTransferReview() {
        app.launchArguments=["--hud-preview","--bank-preview"];app.launch()
        XCTAssertTrue(app.buttons["bank-deposit"].waitForExistence(timeout:30))
        XCTAssertTrue(app.staticTexts["bank-balance"].label.contains("500"))
        let opened=XCTAttachment(screenshot:XCUIScreen.main.screenshot());opened.name="Bank balances and actions";opened.lifetime = .keepAlways;add(opened)
        app.buttons["bank-deposit"].tap();app.buttons["quantity-plus"].tap()
        XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("wallet into the bank"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Reviewed bank deposit";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-confirm"].tap()
        XCTAssertTrue(app.staticTexts["bank-balance"].label.contains("502"));XCTAssertTrue(app.staticTexts["bank-cash"].label.contains("998"))
        app.buttons["bank-withdraw"].tap()
        XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("bank into your wallet"))
        app.buttons["quantity-confirm"].tap()
        XCTAssertTrue(app.staticTexts["bank-balance"].label.contains("501"));XCTAssertTrue(app.staticTexts["bank-cash"].label.contains("999"))
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed bank balances";result.lifetime = .keepAlways;add(result)
        app.buttons["bank-close"].tap();XCTAssertFalse(app.otherElements["bank-dialog"].exists)
    }
    func testBankDragTransfers() {
        app.launchArguments=["--hud-preview","--bank-preview"];app.launch()
        let wallet=app.staticTexts["bank-cash"],bank=app.staticTexts["bank-balance"]
        XCTAssertTrue(wallet.waitForExistence(timeout:30))
        wallet.press(forDuration:0.35,thenDragTo:bank)
        XCTAssertTrue(app.otherElements["item-quantity-dialog"].waitForExistence(timeout:5))
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Deposit")
        let quantity=XCTAttachment(screenshot:XCUIScreen.main.screenshot());quantity.name="Bank drag chooses amount with one deposit action";quantity.lifetime = .keepAlways;add(quantity)
        app.buttons["quantity-confirm"].tap();XCTAssertTrue(bank.label.contains("501"))
        bank.press(forDuration:0.35,thenDragTo:wallet)
        XCTAssertTrue(app.otherElements["item-quantity-dialog"].waitForExistence(timeout:5))
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Withdraw");app.buttons["quantity-confirm"].tap()
        XCTAssertTrue(bank.label.contains("500"));XCTAssertTrue(wallet.label.contains("1,000"))
    }
    func testQuestClassChoiceReview() {
        app.launchArguments=["--hud-preview","--quest-class-preview"];app.launch()
        XCTAssertTrue(app.buttons["quest-class-option-4"].waitForExistence(timeout:30))
        XCTAssertFalse(app.buttons["quest-class-option-1"].isEnabled)
        let choices=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choices.name="Quest class choices";choices.lifetime = .keepAlways;add(choices)
        app.buttons["quest-class-option-4"].tap()
        XCTAssertTrue(app.staticTexts["quest-class-review"].label.contains("Magician"));XCTAssertTrue(app.staticTexts["quest-class-review"].label.contains("quest choice"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Quest class review";review.lifetime = .keepAlways;add(review)
        app.buttons["quest-class-cancel"].tap();app.buttons["quest-class-option-4"].tap();app.buttons["quest-class-confirm"].tap()
        XCTAssertFalse(app.otherElements["quest-class"].exists)
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("Class choice sent"))
    }
    func testClassResetChoiceAndReview() {
        app.launchArguments=["--hud-preview","--class-reset-preview"];app.launch()
        let use=app.buttons["inventory-equip"]
        XCTAssertTrue(app.buttons["inventory-item-0"].waitForExistence(timeout:30))
        app.buttons["inventory-item-0"].tap();use.tap()
        XCTAssertTrue(app.otherElements["class-reset"].waitForExistence(timeout:10))
        XCTAssertFalse(app.buttons["class-reset-option-1"].isEnabled)
        let choices=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choices.name="Class reset choices";choices.lifetime = .keepAlways;add(choices)
        app.buttons["class-reset-option-4"].tap()
        XCTAssertTrue(app.staticTexts["class-reset-review"].label.contains("Magician"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Class reset explicit item consumption review";review.lifetime = .keepAlways;add(review)
        app.buttons["class-reset-cancel"].tap();XCTAssertTrue(app.buttons["class-reset-option-4"].exists)
        app.buttons["class-reset-cancel"].tap();XCTAssertFalse(app.otherElements["class-reset"].exists)
        XCTAssertTrue(app.images["game-world"].label.contains("Class 1 · Reset items 3"))
        use.tap();app.buttons["class-reset-option-4"].tap();app.buttons["class-reset-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Class 4 · Reset items 2"),evaluatedWith:app.images["game-world"]);waitForExpectations(timeout:10)
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("Class changed"))
        let done=XCTAttachment(screenshot:XCUIScreen.main.screenshot());done.name="Confirmed class reset preview";done.lifetime = .keepAlways;add(done)
    }
    func testSpecialChestInformation() {
        app.launchArguments=["--hud-preview","--chest-preview","--chest-information-preview"];app.launch()
        XCTAssertTrue(app.buttons["chest-special"].waitForExistence(timeout:30))
        let world=app.images["game-world"].frame
        app.buttons["chest-special"].tap()
        let text=app.staticTexts["chest-information"]
        XCTAssertTrue(text.label.contains("Apple"));XCTAssertTrue(text.label.contains("Attempt: 7"))
        XCTAssertTrue(text.label.contains("1.25%"));XCTAssertTrue(text.label.contains("Guaranteed at: 50"));XCTAssertTrue(text.label.contains("Your roll: Close"))
        XCTAssertFalse(app.buttons["chest-transfer"].isEnabled)
        let details=XCTAttachment(screenshot:XCUIScreen.main.screenshot());details.name="Special chest information";details.lifetime = .keepAlways;add(details)
        app.buttons["chest-stored"].tap();XCTAssertTrue(app.staticTexts["Select an item"].exists)
        XCTAssertEqual(app.images["game-world"].frame,world)
        let contents=XCTAttachment(screenshot:XCUIScreen.main.screenshot());contents.name="Chest contents with special information tab";contents.lifetime = .keepAlways;add(contents)
    }
    func testChestTransfers() {
        app.launchArguments=["--hud-preview","--chest-preview"];app.launch()
        let chest=app.otherElements["world-chest"]
        XCTAssertTrue(chest.waitForExistence(timeout:30))
        let viewport=app.images["game-world"].frame
        let rock=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@ AND label CONTAINS %@","chest-item-","Rock")).firstMatch
        XCTAssertTrue(rock.label.contains("quantity 5"));rock.tap()
        let opened=XCTAttachment(screenshot:XCUIScreen.main.screenshot());opened.name="Opened shared chest";opened.lifetime = .keepAlways;add(opened)
        app.buttons["chest-transfer"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Take")
        XCTAssertEqual(app.textFields["item-quantity"].value as? String,"5")
        XCTAssertFalse(app.textFields["item-quantity"].isEnabled)
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Whole chest stack review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap()
        app.buttons["chest-inventory"].tap();rock.tap()
        app.buttons["chest-transfer"].tap();app.buttons["quantity-plus"].tap()
        app.buttons["quantity-confirm"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label == %@","Deposit complete."),evaluatedWith:app.staticTexts["chest-status"]);waitForExpectations(timeout:8)
        app.buttons["chest-stored"].tap();rock.tap()
        XCTAssertTrue(rock.label.contains("quantity 7"));app.buttons["chest-transfer"].tap()
        app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label == %@","Items taken."),evaluatedWith:app.staticTexts["chest-status"]);waitForExpectations(timeout:8)
        let complete=XCTAttachment(screenshot:XCUIScreen.main.screenshot());complete.name="Confirmed chest transfer";complete.lifetime = .keepAlways;add(complete)
        app.buttons["chest-close"].tap();XCTAssertFalse(chest.exists)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
    }
    func testPersonalLockerTransfers() {
        app.launchArguments=["--hud-preview","--locker-preview"];app.launch()
        let locker=app.otherElements["personal-locker"]
        XCTAssertTrue(locker.waitForExistence(timeout:30))
        let viewport=app.images["game-world"].frame
        let rock=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@ AND label CONTAINS %@","locker-item-","Rock")).firstMatch
        XCTAssertTrue(rock.label.contains("quantity 5"));rock.tap()
        XCTAssertTrue(app.buttons["locker-transfer"].isEnabled)
        let contents=XCTAttachment(screenshot:XCUIScreen.main.screenshot());contents.name="Physical locker contents and bank summary";contents.lifetime = .keepAlways;add(contents)
        app.buttons["locker-transfer"].tap();app.buttons["quantity-plus"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Withdraw")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Explicit withdrawal quantity review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(rock.label.contains("quantity 5"))
        app.buttons["locker-inventory"].tap();XCTAssertTrue(rock.label.contains("quantity 8"));rock.tap()
        app.buttons["locker-transfer"].tap();app.buttons["quantity-plus"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Deposit")
        let deposit=XCTAttachment(screenshot:XCUIScreen.main.screenshot());deposit.name="Explicit deposit quantity review";deposit.lifetime = .keepAlways;add(deposit)
        app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 6"),evaluatedWith:rock);waitForExpectations(timeout:8)
        XCTAssertEqual(app.staticTexts["locker-status"].label,"Deposit complete.")
        app.buttons["locker-stored"].tap();XCTAssertTrue(rock.label.contains("quantity 7"));rock.tap()
        XCTAssertTrue(app.buttons["locker-transfer"].isEnabled)
        app.buttons["locker-transfer"].tap()
        XCTAssertTrue(app.otherElements["item-quantity-dialog"].waitForExistence(timeout:5))
        app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 5"),evaluatedWith:rock);waitForExpectations(timeout:8)
        XCTAssertEqual(app.staticTexts["locker-status"].label,"Withdrawal complete.")
        let complete=XCTAttachment(screenshot:XCUIScreen.main.screenshot());complete.name="Confirmed locker withdrawal";complete.lifetime = .keepAlways;add(complete)
        app.buttons["locker-close"].tap();XCTAssertFalse(locker.exists)
        XCTAssertTrue(app.buttons["inventory-item-0"].label.contains("quantity 8"))
        XCTAssertEqual(app.images["game-world"].frame,viewport)
    }
    func testUnsentItemChoiceCancelsOnAppSwitch() {
        app.launchArguments=["--hud-preview","--locker-preview"];app.launch()
        XCTAssertTrue(app.otherElements["personal-locker"].waitForExistence(timeout:30))
        app.buttons["locker-item-0"].tap();app.buttons["locker-transfer"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Withdraw")
        XCUIDevice.shared.press(.home);app.activate()
        XCTAssertTrue(app.otherElements["personal-locker"].waitForExistence(timeout:10))
        XCTAssertFalse(app.otherElements["item-quantity-dialog"].exists)
        XCTAssertTrue(app.buttons["locker-item-0"].label.contains("quantity 5"))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="App switching cancels an unsent item choice";image.lifetime = .keepAlways;add(image)
    }
    func testReadOnlyLocker() {
        app.launchArguments=["--hud-preview","--locker-preview","--locker-readonly-preview"];app.launch()
        XCTAssertTrue(app.otherElements["personal-locker"].waitForExistence(timeout:30))
        app.buttons["locker-item-0"].tap();XCTAssertFalse(app.buttons["locker-transfer"].isEnabled)
        XCTAssertTrue(app.staticTexts["locker-status"].label.contains("Read only"))
        app.buttons["locker-inventory"].tap();app.buttons["locker-item-0"].tap();XCTAssertFalse(app.buttons["locker-transfer"].isEnabled)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Remote locker remains read only";image.lifetime = .keepAlways;add(image)
        app.buttons["locker-close"].tap();XCTAssertTrue(app.buttons["inventory-item-0"].label.contains("quantity 8"))
    }

    func testLockerDragAndItemStats() {
        app.launchArguments=["--hud-preview","--locker-preview","--locker-equipment-preview"];app.launch()
        XCTAssertTrue(app.buttons["locker-inventory"].waitForExistence(timeout:30))
        let quiver=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@ AND label CONTAINS %@","locker-item-","Broken Quiver")).firstMatch
        app.buttons["locker-inventory"].tap();XCTAssertTrue(quiver.exists)
        quiver.tap();XCTAssertTrue(app.staticTexts["locker-item-stats"].label.contains("Damage 0–1"))
        let selected=XCTAttachment(screenshot:XCUIScreen.main.screenshot());selected.name="Locker item details aligned below Inventory";selected.lifetime = .keepAlways;add(selected)
        quiver.press(forDuration:0.35,thenDragTo:app.buttons["locker-stored"])
        XCTAssertFalse(app.otherElements["item-quantity-dialog"].exists,"A single item transfers without a quantity confirmation")
        expectation(for:NSPredicate(format:"label == %@","Deposit complete."),evaluatedWith:app.staticTexts["locker-status"]);waitForExpectations(timeout:10)
        XCTAssertFalse(quiver.exists);app.buttons["locker-stored"].tap();XCTAssertTrue(quiver.exists)
        quiver.press(forDuration:0.35,thenDragTo:app.buttons["locker-inventory"])
        expectation(for:NSPredicate(format:"label == %@","Withdrawal complete."),evaluatedWith:app.staticTexts["locker-status"]);waitForExpectations(timeout:10)
        app.buttons["locker-inventory"].tap();XCTAssertTrue(quiver.exists)
        let rock=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@ AND label CONTAINS %@","locker-item-","Rock")).firstMatch
        rock.press(forDuration:0.35,thenDragTo:app.buttons["locker-stored"])
        XCTAssertTrue(app.otherElements["item-quantity-dialog"].waitForExistence(timeout:5))
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Deposit");app.buttons["quantity-cancel"].tap()
        XCTAssertTrue(rock.label.contains("quantity 8"))
        let done=XCTAttachment(screenshot:XCUIScreen.main.screenshot());done.name="Locker drag transfers and cancelled stack choice";done.lifetime = .keepAlways;add(done)
    }
    func testNpcContinuousIdleOriginalFrames() {
        app.launchArguments=["--hud-preview","--idle-npc-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let world=app.images["game-world"];let viewport=world.frame
        for phase in 0..<4 {
            if phase>0 {attack.tap()}
            expectation(for:NSPredicate(format:"value CONTAINS %@","idle NPC · phase \(phase)"),evaluatedWith:world);waitForExpectations(timeout:4)
            XCTAssertEqual(world.frame,viewport)
            let frame=XCTAttachment(screenshot:XCUIScreen.main.screenshot());frame.name="Original continuous NPC idle phase \(phase)";frame.lifetime = .keepAlways;add(frame)
        }
    }
    func testNpcOccasionalIdleOriginalFrames() {
        app.launchArguments=["--hud-preview","--occasional-idle-npc-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let world=app.images["game-world"];let viewport=world.frame
        for index in 0..<12 {
            if index>0 {attack.tap()}
            let style=2+index/4;let phase=index%4
            expectation(for:NSPredicate(format:"value CONTAINS %@","occasional idle · style \(style) · phase \(phase)"),evaluatedWith:world);waitForExpectations(timeout:4)
            XCTAssertEqual(world.frame,viewport)
            if phase==1 || phase==2 {
                let frame=XCTAttachment(screenshot:XCUIScreen.main.screenshot());frame.name="Original occasional NPC idle style \(style) phase \(phase)";frame.lifetime = .keepAlways;add(frame)
            }
        }
    }
    func testSupportSpellCanChoosePlayerOrCreature() {
        app.launchArguments=["--hud-preview","--skills-preview","--npc-support-skill-preview"];app.launch()
        let use=app.buttons["skill-use-270"];XCTAssertTrue(use.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        use.tap();let goat=app.buttons["player-skill-option-npc-17"];XCTAssertTrue(goat.waitForExistence(timeout:3))
        XCTAssertTrue(app.buttons["player-skill-option-42"].exists);XCTAssertTrue(app.buttons["player-skill-option-43"].exists)
        XCTAssertEqual(goat.label,"Goat (4, 5)")
        let choices=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choices.name="Support spell choices preserve players and distinguish a coordinate-labelled creature";choices.lifetime = .keepAlways;add(choices)
        goat.tap();XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Minor Heal on Goat (4, 5)?")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Explicit support-spell review names the creature recipient";review.lifetime = .keepAlways;add(review)
        app.buttons["player-skill-cancel"].tap();app.buttons["player-skill-cancel"].tap();XCTAssertEqual(use.value as? String,"skill uses 0 · HP 100 · Friend HP 40 · Creature HP 40")
        use.tap();goat.tap();app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertEqual(use.value as? String,"skill uses 1 · HP 100 · Friend HP 40 · Creature HP 40");XCTAssertFalse(use.isEnabled)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Confirmed support cooldown without predicted creature healing";sent.lifetime = .keepAlways;add(sent)
    }
    func testDiscoverInspectsCreaturesLocally() {
        app.launchArguments=["--hud-preview","--skills-preview","--discover-skill-preview"];app.launch()
        let use=app.buttons["skill-use-9"];XCTAssertTrue(use.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        use.tap();XCTAssertTrue(app.buttons["npc-skill-option-17"].waitForExistence(timeout:3))
        let choice=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choice.name="Discover chooses a creature for local inspection";choice.lifetime = .keepAlways;add(choice)
        app.buttons["npc-skill-option-17"].tap();XCTAssertFalse(app.buttons["npc-skill-cast"].exists)
        XCTAssertEqual(app.staticTexts["hud-notice"].label,"Goat: no weakness found");XCTAssertTrue(use.isEnabled)
        XCTAssertEqual(use.value as? String,"local inspections · server casts 0 · HP 100 · TP 75")
        let absent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());absent.name="Discover local no-weakness result without cost or cooldown";absent.lifetime = .keepAlways;add(absent)
        use.tap();app.buttons["npc-skill-option-18"].tap()
        XCTAssertEqual(app.staticTexts["hud-notice"].label,"Goat: weakness discovered!");XCTAssertTrue(use.isEnabled)
        XCTAssertEqual(use.value as? String,"local inspections · server casts 0 · HP 100 · TP 75");XCTAssertEqual(app.images["game-world"].frame,viewport)
        let present=XCTAttachment(screenshot:XCUIScreen.main.screenshot());present.name="Discover local positive weakness result from synthetic metadata";present.lifetime = .keepAlways;add(present)
    }
    func testBowMissingArrowsNotice() {
        app.launchArguments=["--hud-preview","--bow-readiness-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        attack.tap();let notice=app.staticTexts["hud-notice"];XCTAssertTrue(notice.waitForExistence(timeout:3))
        XCTAssertEqual(notice.label,"Equip arrows to use this bow.");XCTAssertEqual(app.images["game-world"].frame,viewport)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Bow missing arrows ordinary HUD notice";shot.lifetime = .keepAlways;add(shot)
    }
    func testNamedPlayerDamageReviewAndCancel() {
        app.launchArguments=["--hud-preview","--skills-preview","--npc-skill-preview"];app.launch()
        let use=app.buttons["skill-use-228"];XCTAssertTrue(use.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        use.tap();let friend=app.buttons["player-skill-option-43"];XCTAssertTrue(friend.waitForExistence(timeout:3))
        XCTAssertTrue(app.buttons["player-skill-option-npc-17"].exists)
        let selection=XCTAttachment(screenshot:XCUIScreen.main.screenshot());selection.name="Damage spell player and creature choices";selection.lifetime = .keepAlways;add(selection)
        friend.tap();XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Ultima Blast on Friend?")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Named player damage review";review.lifetime = .keepAlways;add(review)
        app.buttons["player-skill-cancel"].tap();app.buttons["player-skill-cancel"].tap()
        XCTAssertEqual(use.value as? String,"actor casts 0 · HP 100 · creature HP unchanged")
        use.tap();friend.tap();app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"value == %@","actor casts 1 · HP 100 · creature HP unchanged"),evaluatedWith:use);waitForExpectations(timeout:4)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
    }
    func testNamedCreatureSpellReviewAndCancel() {
        app.launchArguments=["--hud-preview","--skills-preview","--npc-skill-preview"];app.launch()
        let use=app.buttons["skill-use-228"];XCTAssertTrue(use.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        use.tap();XCTAssertTrue(app.buttons["player-skill-option-npc-17"].waitForExistence(timeout:3))
        XCTAssertEqual(app.buttons["player-skill-option-npc-17"].label,"Goat (4, 5)");XCTAssertEqual(app.buttons["player-skill-option-npc-18"].label,"Goat (6, 5)")
        let selection=XCTAttachment(screenshot:XCUIScreen.main.screenshot());selection.name="Explicit creature list with coordinates distinguishing two Goats";selection.lifetime = .keepAlways;add(selection)
        app.buttons["player-skill-option-npc-17"].tap();XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Ultima Blast on Goat (4, 5)?")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Named creature Cast review over the live world";review.lifetime = .keepAlways;add(review)
        app.buttons["player-skill-cancel"].tap();app.buttons["player-skill-cancel"].tap();XCTAssertEqual(use.value as? String,"actor casts 0 · HP 100 · creature HP unchanged")
        use.tap();app.buttons["player-skill-option-npc-18"].tap();app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"value == %@","actor casts 1 · HP 100 · creature HP unchanged"),evaluatedWith:use);waitForExpectations(timeout:4)
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(use.isEnabled);XCTAssertEqual(app.images["game-world"].frame,viewport)
        let cooldown=XCTAttachment(screenshot:XCUIScreen.main.screenshot());cooldown.name="Creature spell cooldown without predicted damage";cooldown.lifetime = .keepAlways;add(cooldown)
    }
    func testNamedCreatureSpellReviewClearsOnHome() {
        app.launchArguments=["--hud-preview","--skills-preview","--npc-skill-preview"];app.launch()
        let use=app.buttons["skill-use-228"];XCTAssertTrue(use.waitForExistence(timeout:30));use.tap();app.buttons["player-skill-option-npc-17"].tap()
        XCUIDevice.shared.press(.home);app.activate();XCTAssertFalse(app.buttons["player-skill-cast"].exists)
        XCTAssertEqual(use.value as? String,"actor casts 0 · HP 100 · creature HP unchanged")
        Thread.sleep(forTimeInterval:0.6)
        let canceled=XCTAttachment(screenshot:XCUIScreen.main.screenshot());canceled.name="Home cancels an unsent creature spell review";canceled.lifetime = .keepAlways;add(canceled)
    }
    func testOriginalNpcAttachedEffects() {
        app.launchArguments=["--hud-preview","--npc-effect-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let world=app.images["game-world"];let viewport=world.frame
        for phase in 0..<4 {
            if phase>0 {attack.tap()}
            expectation(for:NSPredicate(format:"value CONTAINS %@","NPC effects · phase \(phase) · hp 100"),evaluatedWith:world);waitForExpectations(timeout:4)
            XCTAssertEqual(world.frame,viewport)
            let frame=XCTAttachment(screenshot:XCUIScreen.main.screenshot());frame.name="Original attached NPC effect phase \(phase)";frame.lifetime = .keepAlways;add(frame)
        }
    }
    func testOriginalPlayerAttachedEffects() {
        app.launchArguments=["--hud-preview","--player-effect-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let world=app.images["game-world"];let viewport=world.frame
        for phase in 0..<4 {
            if phase>0 {attack.tap()}
            expectation(for:NSPredicate(format:"value CONTAINS %@","player effects · phase \(phase) · hp 100"),evaluatedWith:world);waitForExpectations(timeout:4)
            XCTAssertEqual(world.frame,viewport)
            let frame=XCTAttachment(screenshot:XCUIScreen.main.screenshot());frame.name="Original attached player effect phase \(phase)";frame.lifetime = .keepAlways;add(frame)
        }
    }
    func testCoordinateSpellReviewPreparationAndCancel() {
        app.launchArguments=["--hud-preview","--skills-preview","--tile-skill-preview"];app.launch()
        let use=app.buttons["skill-use-224"];XCTAssertTrue(use.waitForExistence(timeout:30));let world=app.images["game-world"];let viewport=world.frame
        let point=world.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.22))
        use.tap();XCTAssertEqual(use.label,"Cancel");XCTAssertEqual(app.staticTexts["skill-cooldown-224"].label,"Choose a tile")
        let choosing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choosing.name="Choose a world tile for Boulders with Cancel";choosing.lifetime = .keepAlways;add(choosing)
        point.tap();XCTAssertTrue(app.buttons["tile-skill-accept"].waitForExistence(timeout:3));XCTAssertTrue(app.staticTexts["tile-skill-text"].label.contains("Cast Boulders at"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Boulders explicit coordinate Cast review over the world";review.lifetime = .keepAlways;add(review)
        app.buttons["tile-skill-cancel"].tap();XCTAssertEqual(use.value as? String,"tile casts 0 · HP 100 · TP 75")
        use.tap();point.tap();app.buttons["tile-skill-accept"].tap()
        expectation(for:NSPredicate(format:"label == %@","Cancel"),evaluatedWith:use);waitForExpectations(timeout:2)
        use.tap();XCTAssertEqual(use.value as? String,"tile casts 0 · HP 100 · TP 75")
        use.tap();point.tap();app.buttons["tile-skill-accept"].tap()
        let preparing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());preparing.name="Reviewed Boulders preparation with a separate Cancel control";preparing.lifetime = .keepAlways;add(preparing)
        expectation(for:NSPredicate(format:"value == %@","tile casts 1 · HP 100 · TP 75"),evaluatedWith:use);waitForExpectations(timeout:8)
        XCTAssertEqual(world.frame,viewport);XCTAssertFalse(use.isEnabled)
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Prepared coordinate spell cooldown without predicted damage or resource cost";sent.lifetime = .keepAlways;add(sent)
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:app.buttons["skill-use-200"]);waitForExpectations(timeout:4)
        app.buttons["skill-use-200"].tap();XCTAssertEqual(app.buttons["skill-use-200"].label,"Cancel");point.tap();app.buttons["tile-skill-accept"].tap()
        expectation(for:NSPredicate(format:"value == %@","tile casts 2 · HP 100 · TP 75"),evaluatedWith:use);waitForExpectations(timeout:5)
        XCTAssertFalse(app.buttons["skill-use-200"].isEnabled);XCTAssertEqual(world.frame,viewport)
        let instant=XCTAttachment(screenshot:XCUIScreen.main.screenshot());instant.name="Small Earth uses the explicit tile route without preparation";instant.lifetime = .keepAlways;add(instant)
    }
    func testCoordinateSpellReviewClearsOnHome() {
        app.launchArguments=["--hud-preview","--skills-preview","--tile-skill-preview"];app.launch()
        let use=app.buttons["skill-use-224"];XCTAssertTrue(use.waitForExistence(timeout:30));let world=app.images["game-world"]
        use.tap();world.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.22)).tap();XCTAssertTrue(app.buttons["tile-skill-accept"].isHittable)
        XCUIDevice.shared.press(.home);app.activate();XCTAssertFalse(app.buttons["tile-skill-accept"].exists)
        XCTAssertEqual(use.label,"Use");XCTAssertEqual(use.value as? String,"tile casts 0 · HP 100 · TP 75")
        Thread.sleep(forTimeInterval:0.6)
        let resumed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());resumed.name="Home cancels an unsent coordinate spell review";resumed.lifetime = .keepAlways;add(resumed)
    }
    func testSleepingNpcOriginalPoseAndIndicator() {
        app.launchArguments=["--hud-preview","--sleeping-npc-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30))
        let world=app.images["game-world"];let viewport=world.frame
        XCTAssertTrue((world.value as? String)?.contains("sleeping NPC · direction 0 · indicator 0")==true)
        let front=XCTAttachment(screenshot:XCUIScreen.main.screenshot());front.name="Original sleeping NPC front pose and first Z frame";front.lifetime = .keepAlways;add(front)
        attack.tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","sleeping NPC · direction 2 · indicator 3"),evaluatedWith:world);waitForExpectations(timeout:4)
        XCTAssertEqual(world.frame,viewport)
        let rear=XCTAttachment(screenshot:XCUIScreen.main.screenshot());rear.name="Original sleeping NPC rear pose and final Z frame";rear.lifetime = .keepAlways;add(rear)
    }
    func testQuestTaskResultPopups() {
        app.launchArguments=["--hud-preview","--quest-task-notice-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        attack.tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Deliver supplies, Preview (failed)"),evaluatedWith:app.staticTexts["hud-notice"]);waitForExpectations(timeout:4)
        let failed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());failed.name="Named quest task failure popup without journal or reward changes";failed.lifetime = .keepAlways;add(failed)
        attack.tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","3/3"),evaluatedWith:app.staticTexts["hud-notice"]);waitForExpectations(timeout:4)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let complete=XCTAttachment(screenshot:XCUIScreen.main.screenshot());complete.name="Quest task count popup in the existing amber notice area";complete.lifetime = .keepAlways;add(complete)
    }
    func testAreaAndPartySkillAvailability() {
        app.launchArguments=["--hud-preview","--skills-preview","--area-party-skill-preview"];app.launch()
        let warcry=app.buttons["skill-use-133"];XCTAssertTrue(warcry.waitForExistence(timeout:30))
        let group=app.buttons["skill-use-287"];XCTAssertTrue(warcry.isEnabled);XCTAssertFalse(group.isEnabled)
        XCTAssertEqual(app.staticTexts["skill-cooldown-287"].label,"Party required")
        XCTAssertFalse(app.buttons["skill-use-224"].isEnabled)
        let viewport=app.images["game-world"].frame
        let ready=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ready.name="Warcry ready and Groupheal requires a confirmed party";ready.lifetime = .keepAlways;add(ready)
        warcry.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(warcry.isEnabled);XCTAssertFalse(group.isEnabled)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:group);waitForExpectations(timeout:3)
        XCTAssertEqual(app.staticTexts["skill-cooldown-287"].label,"Ready")
        let party=XCTAttachment(screenshot:XCUIScreen.main.screenshot());party.name="Confirmed party enables original Groupheal controls";party.lifetime = .keepAlways;add(party)
        group.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(group.isEnabled);XCTAssertEqual(app.images["game-world"].frame,viewport)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 2 · party True · HP 100 · TP 75")
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Area and party cooldowns without predicted vital changes";sent.lifetime = .keepAlways;add(sent)
    }
    func testStaminaCostsAndReadiness() {
        app.launchArguments=["--hud-preview","--stamina-cost-preview"];app.launch()
        let use=app.buttons.matching(NSPredicate(format:"identifier BEGINSWITH %@","skill-use-")).firstMatch
        let readiness=app.staticTexts.matching(NSPredicate(format:"identifier BEGINSWITH %@","skill-cooldown-")).firstMatch
        XCTAssertTrue(use.waitForExistence(timeout:30));XCTAssertFalse(use.isEnabled)
        XCTAssertEqual(readiness.label,"Requires 10 stamina");XCTAssertTrue(app.images["Stamina 0 of 100"].exists)
        let empty=XCTAttachment(screenshot:XCUIScreen.main.screenshot());empty.name="Confirmed zero stamina and explicit skill cost";empty.lifetime = .keepAlways;add(empty)
        app.buttons["Attack"].tap();XCTAssertTrue(use.isEnabled);XCTAssertEqual(readiness.label,"Ready")
        XCTAssertTrue(app.images["Stamina 10 of 100"].exists);XCTAssertTrue(app.images["Health 100 of 100"].exists)
        let ready=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ready.name="Confirmed stamina enables affordable skill";ready.lifetime = .keepAlways;add(ready)
        app.buttons["Attack"].tap();XCTAssertFalse(use.isEnabled);XCTAssertEqual(readiness.label,"Requires 10 stamina")
    }
    func testSkillResourceBarsStaySeparateFromHealth() {
        app.launchArguments=["--hud-preview","--skill-resources-preview"];app.launch()
        let attack=app.buttons["Attack"];XCTAssertTrue(attack.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        XCTAssertTrue(app.images["Health 100 of 100"].exists);XCTAssertTrue(app.images["TP 75 of 100"].exists);XCTAssertTrue(app.images["Stamina 60 of 100"].exists)
        attack.tap()
        XCTAssertTrue(app.images["Health 100 of 100"].exists);XCTAssertTrue(app.images["TP 20 of 100"].exists);XCTAssertTrue(app.images["Stamina 60 of 100"].exists)
        let mana=XCTAttachment(screenshot:XCUIScreen.main.screenshot());mana.name="Mode0 changes only the original TP bar";mana.lifetime = .keepAlways;add(mana)
        attack.tap()
        XCTAssertTrue(app.images["Health 100 of 100"].exists);XCTAssertTrue(app.images["TP 20 of 100"].exists);XCTAssertTrue(app.images["Stamina 10 of 100"].exists)
        let stamina=XCTAttachment(screenshot:XCUIScreen.main.screenshot());stamina.name="Mode1 changes stamina and survives own appearance refresh";stamina.lifetime = .keepAlways;add(stamina)
        attack.tap()
        XCTAssertTrue(app.images["Health 100 of 100"].exists);XCTAssertTrue(app.images["TP 20 of 100"].exists);XCTAssertTrue(app.images["Stamina 100 of 100"].exists)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let full=XCTAttachment(screenshot:XCUIScreen.main.screenshot());full.name="Confirmed full stamina keeps unchanged health and TP";full.lifetime = .keepAlways;add(full)
    }
    func testNamedPlayerHealChoiceAndReview() {
        app.launchArguments=["--hud-preview","--skills-preview","--player-heal-skill-preview"];app.launch()
        let use=app.buttons["skill-use-270"];XCTAssertTrue(use.waitForExistence(timeout:30));let viewport=app.images["game-world"].frame
        use.tap();let friend=app.buttons["player-skill-option-43"];XCTAssertTrue(friend.waitForExistence(timeout:3))
        XCTAssertTrue(app.buttons["player-skill-option-42"].exists)
        let choices=XCTAttachment(screenshot:XCUIScreen.main.screenshot());choices.name="Original wood player-heal target list";choices.lifetime = .keepAlways;add(choices)
        friend.tap();XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Minor Heal on Friend?")
        XCTAssertEqual(use.value as? String,"skill uses 0 · HP 100 · Friend HP 40")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Explicit named heal review before any request";review.lifetime = .keepAlways;add(review)
        app.buttons["player-skill-cancel"].tap();XCTAssertTrue(friend.isHittable)
        app.buttons["player-skill-cancel"].tap();XCTAssertFalse(friend.exists)
        XCTAssertEqual(use.value as? String,"skill uses 0 · HP 100 · Friend HP 40")
        use.tap();app.buttons["player-skill-option-43"].tap();app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(use.isEnabled);XCTAssertEqual(app.images["game-world"].frame,viewport)
        XCTAssertEqual(use.value as? String,"skill uses 1 · HP 100 · Friend HP 40")
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Targeted-heal cooldown with unchanged authoritative player vitals";sent.lifetime = .keepAlways;add(sent)
        app.buttons["skill-use-296"].tap();app.buttons["player-skill-option-42"].tap()
        XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Holy Shield on Preview?")
        app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(app.buttons["skill-use-296"].isEnabled);XCTAssertEqual(use.value as? String,"skill uses 2 · HP 100 · Friend HP 40")
        let shield=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shield.name="Named own-player shield selection with independent cooldown";shield.lifetime = .keepAlways;add(shield)

    }
    func testPlayerHealReviewCancelsOnBackground() {
        app.launchArguments=["--hud-preview","--skills-preview","--player-heal-skill-preview"];app.launch()
        let use=app.buttons["skill-use-270"];XCTAssertTrue(use.waitForExistence(timeout:30));use.tap();app.buttons["player-skill-option-43"].tap()
        XCTAssertTrue(app.buttons["player-skill-cast"].isHittable)
        XCUIDevice.shared.press(.home);app.activate()
        XCTAssertFalse(app.buttons["player-skill-cast"].exists);XCTAssertTrue(use.isEnabled)
        XCTAssertEqual(use.value as? String,"skill uses 0 · HP 100 · Friend HP 40")
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Returning from Home discards unsent heal review";shot.lifetime = .keepAlways;add(shot)
    }
    func testSpecialSkillAvailability() {
        app.launchArguments=["--hud-preview","--skills-preview","--area-party-skill-preview","--special-skill-preview"];app.launch()
        let use=app.buttons["skill-use-571"];XCTAssertTrue(use.waitForExistence(timeout:30));XCTAssertTrue(use.isEnabled)
        XCTAssertEqual(app.staticTexts["skill-name-571"].label,"Puppet");XCTAssertFalse(app.buttons["skill-use-224"].isEnabled)
        let viewport=app.images["game-world"].frame
        let ready=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ready.name="Original Puppet artwork and deliberate special-skill Use";ready.lifetime = .keepAlways;add(ready)
        use.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:4)
        XCTAssertFalse(use.isEnabled);XCTAssertEqual(app.images["game-world"].frame,viewport)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 1 · party False · HP 100 · TP 75")
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Special skill cooldown without fabricated outcome or target";sent.lifetime = .keepAlways;add(sent)
    }
    func testClosingSkillsCancelsPreparation() {
        app.launchArguments=["--hud-preview","--skills-preview","--prepared-self-skill-preview"];app.launch()
        let use=app.buttons["skill-use-14"];XCTAssertTrue(use.waitForExistence(timeout:30));use.tap()
        expectation(for:NSPredicate(format:"label == %@","Cancel"),evaluatedWith:use);waitForExpectations(timeout:2)
        app.buttons["hud-panel-close"].tap();app.buttons["hud-skills"].tap()
        XCTAssertTrue(use.waitForExistence(timeout:3));XCTAssertTrue(use.isEnabled);XCTAssertEqual(use.label,"Use")
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 0 · HP 100 · TP 75")
        let closed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());closed.name="Closing Skills cancels the unsent preparation";closed.lifetime = .keepAlways;add(closed)
    }
    func testOfficialDashArtwork() {
        app.launchArguments=["--hud-preview","--skills-preview","--self-skill-preview"];app.launch()
        let assign=app.buttons["skill-quick-cast-6"];XCTAssertTrue(assign.waitForExistence(timeout:30))
        XCTAssertFalse(app.buttons["skill-pin-6"].exists)
        app.buttons["skill-quick-cast-6"].tap()
        XCTAssertEqual(app.buttons["hud-quick-cast"].label,"Spell slot 1: Dash")
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Official Dash running-person artwork in Skills and quick cast";shot.lifetime = .keepAlways;add(shot)
    }
    func testSpeechCacheChurnKeepsActiveImages() {
        app.launchArguments=["--world-feedback-preview","--verify-speech-cache"];app.launch()
        let health=app.images["hud-status-0"];XCTAssertTrue(health.waitForExistence(timeout:30))
        XCTAssertEqual(health.value as? String,"Speech cache churn passed")
    }
    func testSessionVitalsReceiveToDisplay() {
        app.launchArguments=["--session-vitals-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","20 receive-to-display samples"),evaluatedWith:app.images["hud-status-0"]);waitForExpectations(timeout:20)
        XCTAssertTrue((app.images["hud-status-0"].value as? String ?? "").contains("idle timer restored"))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Offline session receive-to-display path and restored idle timer";shot.lifetime = .keepAlways;add(shot)
        app.buttons["Leave world"].tap();XCTAssertFalse(world.exists)
    }
    func testDisplayBurstCoalescesPanels() {
        app.launchArguments=["--session-vitals-preview","--verify-display-burst"];app.launch()
        let health=app.images["hud-status-0"];XCTAssertTrue(health.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Burst coalescing passed"),evaluatedWith:health);waitForExpectations(timeout:25)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Offline packet burst with immediate HP and coalesced panels";shot.lifetime = .keepAlways;add(shot)
        app.buttons["Leave world"].tap()
    }
    func testSessionFeatureBindingsRefuseUnavailableActions() {
        app.launchArguments=["--world-feedback-preview","--verify-feature-bindings"];app.launch()
        let result=app.staticTexts["feature-bindings-result"];XCTAssertTrue(result.waitForExistence(timeout:30));XCTAssertEqual(result.label,"Feature bindings passed")
    }
    func testStableActionUpdatesAvoidLayoutAndKeepReadinessLive() {
        app.launchArguments=["--world-feedback-preview","--verify-action-refresh"];app.launch()
        let health=app.images["hud-status-0"];XCTAssertTrue(health.waitForExistence(timeout:30))
        XCTAssertTrue((health.value as? String ?? "").contains("0 root layouts · live readiness passed"))
    }
    func testHudTeardownWithActiveSkillReview() {
        app.launchArguments=["--world-feedback-preview","--verify-hud-teardown"];app.launch()
        let result=app.staticTexts["teardown-result"];XCTAssertTrue(result.waitForExistence(timeout:30));XCTAssertEqual(result.label,"Active skill teardown passed")
    }
    func testVitalsDisplayCallbackTiming() {
        app.launchArguments=["--world-feedback-preview","--feedback-vitals","--hud-profile"];app.launch()
        let hp=app.images["hud-status-0"],world=app.images["game-world"]
        XCTAssertTrue(hp.waitForExistence(timeout:30))
        for count in 1...4 {
            app.buttons["hud-sit"].tap()
            expectation(for:NSPredicate(format:"value == %@","HUD latency samples \(count)"),evaluatedWith:world);waitForExpectations(timeout:5)
            if count == 2 { XCUIDevice.shared.press(.home);app.activate() }
        }
    }
    func testVitalsUpdateWithoutWorldRenderOrHudLayout() {
        app.launchArguments=["--world-feedback-preview","--feedback-vitals"];app.launch()
        let hp=app.images["hud-status-0"],world=app.images["game-world"]
        XCTAssertTrue(hp.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Offline feedback"),evaluatedWith:world);waitForExpectations(timeout:10)
        for amount in [75,25,0,100] {
            app.buttons["hud-sit"].tap()
            XCTAssertEqual(hp.label,"Health \(amount) of 100")
            XCTAssertEqual(app.images["hud-status-1"].label,"TP \(amount) of 100")
            XCTAssertEqual(app.images["hud-status-2"].label,"Stamina \(amount) of 100")
            let diagnostics=hp.value as? String ?? "Missing vitals diagnostics"
            XCTAssertTrue(diagnostics.contains("duplicate updates 0 · root layouts 0"),diagnostics)
            if amount == 25 || amount == 100 {
                let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Immediate status bars at \(amount) percent";shot.lifetime = .keepAlways;add(shot)
            }
        }
    }
    func testQuickCastPersistsPerCharacter() {
        let args=["--hud-preview","--skills-preview","--prepared-self-skill-preview","--persist-quick-cast-preview"]
        app.launchArguments=args;app.launch()
        let assign=app.buttons["skill-quick-cast-18"],second=app.buttons["skill-quick-cast-2-14"]
        XCTAssertTrue(assign.waitForExistence(timeout:30))
        if assign.value as? String == "Assigned" {assign.tap()}
        if second.value as? String == "Assigned" {second.tap()}
        assign.tap();second.tap()
        XCTAssertEqual(assign.value as? String,"Assigned");XCTAssertEqual(second.value as? String,"Assigned")
        let label=app.buttons["hud-quick-cast"].label,secondLabel=app.buttons["hud-quick-cast-2"].label
        app.terminate();app.launch();XCTAssertTrue(assign.waitForExistence(timeout:30))
        XCTAssertEqual(assign.value as? String,"Assigned");XCTAssertEqual(second.value as? String,"Assigned")
        XCTAssertEqual(app.buttons["hud-quick-cast"].label,label);XCTAssertEqual(app.buttons["hud-quick-cast-2"].label,secondLabel)
        let restored=XCTAttachment(screenshot:XCUIScreen.main.screenshot());restored.name="Both character spell slots restored";restored.lifetime = .keepAlways;add(restored)
        app.terminate();app.launchArguments=args+["--other-character-preview"];app.launch();XCTAssertTrue(assign.waitForExistence(timeout:30))
        XCTAssertEqual(app.buttons["hud-quick-cast"].label,"Assign spell slot 1");XCTAssertEqual(app.buttons["hud-quick-cast-2"].label,"Assign spell slot 2")
        app.terminate();app.launchArguments=args;app.launch();XCTAssertTrue(assign.waitForExistence(timeout:30))
        assign.tap();app.terminate();app.launch();XCTAssertTrue(assign.waitForExistence(timeout:30))
        XCTAssertEqual(app.buttons["hud-quick-cast"].label,"Assign spell slot 1");XCTAssertEqual(app.buttons["hud-quick-cast-2"].label,secondLabel)
        second.tap()
    }
    func testCenteredControlsAndSecondSpellSlot() {
        app.launchArguments=["--hud-preview","--skills-preview","--prepared-self-skill-preview","--quick-cast-preview"];app.launch()
        let first=app.buttons["skill-quick-cast-14"],second=app.buttons["skill-quick-cast-2-18"]
        XCTAssertTrue(first.waitForExistence(timeout:30))
        XCTAssertEqual(first.label,"Assign to slot 1");XCTAssertEqual(second.label,"Assign to slot 2")
        first.tap();second.tap()
        XCTAssertEqual(first.label,"Clear slot 1");XCTAssertEqual(second.label,"Clear slot 2")
        app.otherElements["skills-panel"].scrollViews.firstMatch.swipeDown()
        let skills=XCTAttachment(screenshot:XCUIScreen.main.screenshot());skills.name="Separate assignment buttons for both spell slots";skills.lifetime = .keepAlways;add(skills)
        app.buttons["hud-skills"].tap()
        let doll=app.buttons["hud-paperdoll"],sit=app.buttons["hud-sit"],attack=app.buttons["Attack"]
        let northwest=app.buttons["Move northwest"],southeast=app.buttons["Move southeast"]
        let one=app.buttons["hud-quick-cast"],two=app.buttons["hud-quick-cast-2"],world=app.images["game-world"],viewport=app.images["game-world"].frame
        for button in [doll,sit,northwest,southeast,attack,one,two] {
            XCTAssertTrue(button.isHittable);XCTAssertGreaterThanOrEqual(button.frame.width,44);XCTAssertGreaterThanOrEqual(button.frame.height,44)
        }
        XCTAssertEqual(doll.frame.minX,sit.frame.minX);XCTAssertLessThan(doll.frame.maxY,sit.frame.minY)
        XCTAssertLessThan(doll.frame.maxX,northwest.frame.minX);XCTAssertLessThan(southeast.frame.maxX,attack.frame.minX)
        XCTAssertLessThan(attack.frame.maxX,one.frame.minX);XCTAssertEqual(one.frame.minX,two.frame.minX);XCTAssertLessThan(one.frame.maxY,two.frame.minY)
        let layout=XCTAttachment(screenshot:XCUIScreen.main.screenshot());layout.name="Centered D-pad and Attack with Paperdoll Sit and two spell slots";layout.lifetime = .keepAlways;add(layout)
        two.tap()
        expectation(for:NSPredicate(format:"value == %@","skill uses 1 · HP 100 · TP 75"),evaluatedWith:world);waitForExpectations(timeout:10)
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Cooldown"),evaluatedWith:two);waitForExpectations(timeout:4)
        XCTAssertEqual(one.value as? String,"Ready");XCTAssertTrue(app.staticTexts["quick-cast-countdown-2"].exists)
        XCTAssertEqual(world.frame,viewport)
        let cooldown=XCTAttachment(screenshot:XCUIScreen.main.screenshot());cooldown.name="Independent second-slot cooldown with first slot ready";cooldown.lifetime = .keepAlways;add(cooldown)
        app.buttons["hud-skills"].tap();second.tap();XCTAssertEqual(two.label,"Assign spell slot 2")
        XCTAssertNotEqual(one.label,"Assign spell slot 1")
    }
    func testQuickCastAssignmentAndUse() {
        app.launchArguments=["--hud-preview","--skills-preview","--prepared-self-skill-preview","--quick-cast-preview"];app.launch()
        let assign=app.buttons["skill-quick-cast-18"]
        XCTAssertTrue(assign.waitForExistence(timeout:30));assign.tap()
        XCTAssertEqual(assign.value as? String,"Assigned")
        let quick=app.buttons["hud-quick-cast"];let sit=app.buttons["hud-sit"]
        XCTAssertGreaterThanOrEqual(quick.frame.width,44);XCTAssertGreaterThanOrEqual(sit.frame.width,44)
        XCTAssertGreaterThan(quick.frame.minX,sit.frame.maxX)
        let assigned=XCTAttachment(screenshot:XCUIScreen.main.screenshot());assigned.name="Quick cast assigned in Spells";assigned.lifetime = .keepAlways;add(assigned)
        quick.tap()
        expectation(for:NSPredicate(format:"value == %@","skill uses 1 · HP 100 · TP 75"),evaluatedWith:app.images["game-world"]);waitForExpectations(timeout:10)
        XCTAssertTrue(quick.isEnabled)
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Cooldown"),evaluatedWith:quick);waitForExpectations(timeout:4)
        XCTAssertTrue(app.staticTexts["quick-cast-countdown"].exists)
        quick.tap();XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("Cooldown"))
        let cast=XCTAttachment(screenshot:XCUIScreen.main.screenshot());cast.name="Compact Sit and quick cast cooldown";cast.lifetime = .keepAlways;add(cast)
        expectation(for:NSPredicate(format:"value == %@","Ready"),evaluatedWith:quick);waitForExpectations(timeout:10)
        app.buttons["hud-skills"].tap()
        XCTAssertEqual(assign.value as? String,"Assigned");assign.tap()
        XCTAssertEqual(quick.label,"Assign spell slot 1")
        app.buttons["hud-skills"].tap();quick.tap();XCTAssertTrue(assign.isHittable)
    }
    func testQuickCastPreservesTargetReview() {
        app.launchArguments=["--hud-preview","--skills-preview","--player-heal-skill-preview"];app.launch()
        let assign=app.buttons["skill-quick-cast-2-270"];XCTAssertTrue(assign.waitForExistence(timeout:30));assign.tap()
        app.buttons["hud-quick-cast-2"].tap()
        let friend=app.buttons["player-skill-option-43"];XCTAssertTrue(friend.waitForExistence(timeout:3));friend.tap()
        XCTAssertEqual(app.staticTexts["player-skill-review"].label,"Cast Minor Heal on Friend?")
        app.buttons["player-skill-cast"].tap()
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Cooldown"),evaluatedWith:app.buttons["hud-quick-cast-2"]);waitForExpectations(timeout:4)
        app.buttons["hud-skills"].tap()
        XCTAssertEqual(app.buttons["skill-use-270"].value as? String,"skill uses 1 · HP 100 · Friend HP 40")
    }
    func testPreparedSelfSkillCancelAndCompletion() {
        app.launchArguments=["--hud-preview","--skills-preview","--prepared-self-skill-preview"];app.launch()
        let use=app.buttons["skill-use-14"];XCTAssertTrue(use.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:use);waitForExpectations(timeout:5)
        let viewport=app.images["game-world"].frame
        use.tap()
        expectation(for:NSPredicate(format:"label == %@","Cancel"),evaluatedWith:use);waitForExpectations(timeout:2)
        XCTAssertFalse(app.buttons["skills-refresh"].isEnabled)
        XCTAssertFalse(app.buttons["skill-use-1"].isEnabled)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 0 · HP 100 · TP 75")
        let preparing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());preparing.name="Original cooking preparation with Cancel and unchanged player vitals";preparing.lifetime = .keepAlways;add(preparing)
        use.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill use canceled."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:3)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 0 · HP 100 · TP 75")
        let mount=app.buttons["skill-use-18"];mount.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:6)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 1 · HP 100 · TP 75")
        XCTAssertFalse(mount.isEnabled);XCTAssertEqual(app.images["game-world"].frame,viewport)
        let completed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());completed.name="Completed local preparation with confirmed roster cooldown";completed.lifetime = .keepAlways;add(completed)
    }
    func testInstantSelfSkillUseAndCooldown() {
        app.launchArguments=["--hud-preview","--skills-preview","--self-skill-preview"];app.launch()
        let use=app.buttons["skill-use-1"];XCTAssertTrue(use.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:use);waitForExpectations(timeout:5)
        XCTAssertFalse(app.buttons["skill-use-4"].isEnabled)
        let frame=app.images["game-world"].frame
        let ready=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ready.name="Self-use skills with original icons and separate touch buttons";ready.lifetime = .keepAlways;add(ready)
        use.tap()
        expectation(for:NSPredicate(format:"label == %@","Skill sent."),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:6)
        XCTAssertFalse(use.isEnabled)
        XCTAssertTrue(app.staticTexts["skill-cooldown-1"].label.contains("Cooldown"))
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 1 · HP 100 · TP 75")
        XCTAssertEqual(app.images["game-world"].frame,frame)
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Server cooldown follows one skill request without predicted vitals";sent.lifetime = .keepAlways;add(sent)
    }
    func testSelfSkillRefusal() {
        app.launchArguments=["--hud-preview","--skills-preview","--self-skill-preview","--self-skill-refusal-preview"];app.launch()
        let use=app.buttons["skill-use-1"];XCTAssertTrue(use.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:use);waitForExpectations(timeout:5);use.tap()
        expectation(for:NSPredicate(format:"label == %@","You are exhausted (no more tp)"),evaluatedWith:app.staticTexts["skills-status"]);waitForExpectations(timeout:6)
        XCTAssertTrue(use.isEnabled)
        XCTAssertEqual(app.images["game-world"].value as? String,"skill uses 1 · HP 100 · TP 75")
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Original no-TP refusal with unchanged player vitals";shot.lifetime = .keepAlways;add(shot)
    }
    func testDashTrailMidpointArtwork() {
        app.launchArguments=["--dash-preview","--dash-middle"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","phase 0.50"),evaluatedWith:world);waitForExpectations(timeout:10)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Original translucent Dash trail at midpoint";shot.lifetime = .keepAlways;add(shot)
    }
    func testDashPresentation() {
        for (phase,value) in [("start","0.00"),("middle","0.50"),("end","1.00")] {
            app.launchArguments=["--dash-preview","--dash-"+phase];app.launch()
            let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
            expectation(for:NSPredicate(format:"value CONTAINS %@","phase "+value),evaluatedWith:world);waitForExpectations(timeout:10)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Dash "+phase;shot.lifetime = .keepAlways;add(shot)
            app.terminate()
        }
    }
    func testHarvestActivityPhases() {
        for (flag,label) in [("--harvest-waiting","Waiting to harvest…"),("--harvest-active","Harvesting…"),("--harvest-confirming","Confirming harvest…")] {
            app.launchArguments=["--world-feedback-preview","--feedback-harvest",flag];app.launch()
            let notice=app.staticTexts["hud-harvest-progress"]
            XCTAssertTrue(notice.waitForExistence(timeout:30))
            XCTAssertEqual(notice.label,label)
            XCTAssertTrue(app.buttons["Attack"].exists)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name=label;shot.lifetime = .keepAlways;add(shot)
            app.terminate()
        }
    }
    func testNodeInspectionAvailabilityAndDestination() {
        app.launchArguments=["--world-feedback-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        world.tap();let notice=app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.label.contains("Grimite"));XCTAssertTrue(notice.label.contains("unknown"))
        XCTAssertTrue(app.otherElements["world-destination"].exists)
        let unknown=XCTAttachment(screenshot:XCUIScreen.main.screenshot());unknown.name="Node name, unknown availability and travel destination";unknown.lifetime = .keepAlways;add(unknown)
        app.buttons["Attack"].tap()
        world.tap();XCTAssertTrue(notice.label.contains("Reported: 0/"));XCTAssertFalse(notice.label.contains("depleted"))
        app.buttons["Attack"].tap();world.tap();XCTAssertTrue(notice.label.contains("Reported: 1/"))
        let known=XCTAttachment(screenshot:XCUIScreen.main.screenshot());known.name="Live reported node amount and capacity";known.lifetime = .keepAlways;add(known)
    }
    func testQuickCastUnavailableReasonAndCountdown() {
        app.launchArguments=["--world-feedback-preview","--feedback-quick-cast"];app.launch()
        let assign=app.buttons["skill-quick-cast-1"];XCTAssertTrue(assign.waitForExistence(timeout:30));assign.tap()
        app.buttons["hud-quick-cast"].tap()
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("TP"))
        XCTAssertEqual(app.images["game-world"].value as? String,"Offline feedback · casts 0")
        let unavailable=XCTAttachment(screenshot:XCUIScreen.main.screenshot());unavailable.name="Quick cast explains missing TP without casting";unavailable.lifetime = .keepAlways;add(unavailable)
        app.buttons["hud-skills"].tap();app.buttons["Attack"].tap();app.buttons["hud-quick-cast"].tap()
        XCTAssertTrue(app.staticTexts["quick-cast-countdown"].exists)
        XCTAssertTrue((app.buttons["hud-quick-cast"].value as? String)?.contains("Cooldown")==true)
        XCTAssertFalse(app.staticTexts["hud-notice"].exists)
        let cooldown=XCTAttachment(screenshot:XCUIScreen.main.screenshot());cooldown.name="Visible quick-cast cooldown badge";cooldown.lifetime = .keepAlways;add(cooldown)
    }
    func testSpellTargetHighlightAndReview() {
        app.launchArguments=["--world-feedback-preview","--feedback-target","--verify-target-refresh"];app.launch()
        let use=app.buttons["skill-use-228"];XCTAssertTrue(use.waitForExistence(timeout:30));use.tap()
        app.buttons["player-skill-option-npc-17"].tap()
        let marker=app.otherElements["world-spell-target"]
        XCTAssertTrue(marker.waitForExistence(timeout:5));XCTAssertTrue(app.staticTexts["skill-target-caption"].label.contains("Goat"))
        let review=app.staticTexts["player-skill-review"]
        XCTAssertTrue(review.label.contains("Ultima Blast"))
        expectation(for:NSPredicate(format:"value CONTAINS %@","100 unchanged target updates"),evaluatedWith:app.otherElements["player-skill-target"]);waitForExpectations(timeout:5)
        XCTAssertLessThan(marker.frame.maxY,app.staticTexts["player-skill-review"].frame.minY)
        let npc=XCTAttachment(screenshot:XCUIScreen.main.screenshot());npc.name="Selected creature stays visible above spell review";npc.lifetime = .keepAlways;add(npc)
        app.buttons["player-skill-cancel"].tap();XCTAssertFalse(marker.exists);app.buttons["player-skill-cancel"].tap()
        app.buttons["skill-use-270"].tap();app.buttons["player-skill-option-43"].tap()
        XCTAssertTrue(marker.waitForExistence(timeout:5));XCTAssertTrue(app.staticTexts["skill-target-caption"].label.contains("Friend"))
        let player=XCTAttachment(screenshot:XCUIScreen.main.screenshot());player.name="Named player highlighted before casting";player.lifetime = .keepAlways;add(player)
        app.buttons["player-skill-cancel"].tap();XCTAssertFalse(marker.exists)
    }
    func testTransientEntityNoticeDoesNotFlash() {
        app.launchArguments=["--world-feedback-preview","--verify-entity-notice-grace"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","notice grace passed"),evaluatedWith:world);waitForExpectations(timeout:10)
        XCTAssertFalse(app.staticTexts["hud-entity-visibility"].exists)
    }
    func testDistantEntityWarningWithoutHaze() {
        app.launchArguments=["--world-feedback-preview","--feedback-distance"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30));expectation(for:NSPredicate(format:"value CONTAINS %@","distant entity warning"),evaluatedWith:world);waitForExpectations(timeout:15);XCTAssertTrue(app.staticTexts["world-distance-notice"].exists)
        XCTAssertTrue(app.buttons["Attack"].isHittable)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Unshaded terrain with quiet distant-NPC warning";shot.lifetime = .keepAlways;add(shot)
    }
    func testEntityVisibilityNotice() {
        app.launchArguments=["--world-feedback-preview","--feedback-visibility"];app.launch()
        let notice=app.staticTexts["hud-entity-visibility"]
        XCTAssertTrue(notice.waitForExistence(timeout:30));XCTAssertEqual(notice.label,"Unseen attacker—refreshing…")
        XCTAssertTrue(app.staticTexts["hud-recovery"].exists)
        let first=XCTAttachment(screenshot:XCUIScreen.main.screenshot());first.name="Missing attacker alongside recovery status";first.lifetime = .keepAlways;add(first)
        app.buttons["Attack"].tap();expectation(for:NSPredicate(format:"exists == false"),evaluatedWith:notice);waitForExpectations(timeout:3)
        let second=XCTAttachment(screenshot:XCUIScreen.main.screenshot());second.name="Nearby entity recovery notice";second.lifetime = .keepAlways;add(second)
        app.buttons["Attack"].tap();expectation(for:NSPredicate(format:"exists == false"),evaluatedWith:notice);waitForExpectations(timeout:3)
        XCTAssertTrue(app.staticTexts["hud-recovery"].exists)
    }
    func testPositionRecoveryNotice() {
        app.launchArguments=["--world-feedback-preview","--feedback-recovery"];app.launch()
        let recovery=app.staticTexts["hud-recovery"];XCTAssertTrue(recovery.waitForExistence(timeout:30));XCTAssertEqual(recovery.label,"Checking position…")
        let checking=XCTAttachment(screenshot:XCUIScreen.main.screenshot());checking.name="Compact position recovery status";checking.lifetime = .keepAlways;add(checking)
        app.buttons["Attack"].tap();XCTAssertFalse(recovery.exists)
        app.buttons["Attack"].tap();XCTAssertTrue(recovery.label.contains("reconnect"))
        let reconnect=XCTAttachment(screenshot:XCUIScreen.main.screenshot());reconnect.name="Unconfirmed position explains reconnection requirement";reconnect.lifetime = .keepAlways;add(reconnect)
    }
    func testSkillsHaveNoPinControls() {
        app.launchArguments=["--hud-preview","--skills-preview"];app.launch()
        XCTAssertTrue(app.buttons["skill-use-1"].waitForExistence(timeout:30))
        XCTAssertFalse(app.buttons["skill-pin-1"].exists)
        XCTAssertTrue(app.buttons["skill-quick-cast-1"].exists)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Skills with Use and quick cast, without Pin";shot.lifetime = .keepAlways;add(shot)
    }

    func testKnownSkillsBrowser() {
        app.launchArguments=["--hud-preview","--skills-preview"];app.launch()
        let name=app.staticTexts["skill-name-1"]
        XCTAssertTrue(name.waitForExistence(timeout:30));XCTAssertEqual(name.label,"Tiny Selfheal")
        let viewport=app.images["game-world"].frame
        XCTAssertEqual(app.staticTexts["skill-cooldown-1"].label,"Ready")
        XCTAssertTrue(app.staticTexts["skill-cooldown-4"].label.contains("Cooldown"))
        let list=XCTAttachment(screenshot:XCUIScreen.main.screenshot());list.name="Known skills with original icons and cooldowns";list.lifetime = .keepAlways;add(list)
        XCTAssertTrue(app.buttons["skills-refresh"].isHittable);app.buttons["skills-refresh"].tap()
        expectation(for:NSPredicate(format:"enabled == true"),evaluatedWith:app.buttons["skills-refresh"]);waitForExpectations(timeout:5)
        app.buttons["hud-bag"].tap();XCTAssertEqual(app.images["game-world"].frame,viewport)
        app.buttons["hud-skills"].tap();XCTAssertTrue(name.exists)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let reopened=XCTAttachment(screenshot:XCUIScreen.main.screenshot());reopened.name="Skills reopened without moving camera or controls";reopened.lifetime = .keepAlways;add(reopened)
    }
    func testCachedEmptySkillsOpenImmediatelyWithoutRequest() {
        app.launchArguments=["--hud-preview","--skills-preview","--skills-cached-empty-preview"];app.launch()
        let status=app.staticTexts["skills-status"]
        XCTAssertTrue(status.waitForExistence(timeout:30))
        XCTAssertEqual(status.label,"No learned skills.")
        let refresh=app.buttons["skills-refresh"]
        XCTAssertEqual(refresh.value as? String,"skill refresh requests 0")
        app.buttons["hud-bag"].tap();app.buttons["hud-skills"].tap()
        XCTAssertEqual(status.label,"No learned skills.")
        XCTAssertEqual(refresh.value as? String,"skill refresh requests 0")
        app.buttons["skills-refresh"].tap()
        XCTAssertEqual(refresh.value as? String,"skill refresh requests 1")
        let empty=XCTAttachment(screenshot:XCUIScreen.main.screenshot());empty.name="Confirmed empty skills open instantly without a redundant request";empty.lifetime = .keepAlways;add(empty)
    }
    func testEmptySkillsBrowser() {
        app.launchArguments=["--hud-preview","--skills-preview","--skills-empty-preview"];app.launch()
        let status=app.staticTexts["skills-status"];XCTAssertTrue(status.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"label == %@","No learned skills."),evaluatedWith:status);waitForExpectations(timeout:5)
        XCTAssertFalse(app.staticTexts["skill-name-1"].exists);XCTAssertTrue(app.buttons["skills-refresh"].isHittable)
        let empty=XCTAttachment(screenshot:XCUIScreen.main.screenshot());empty.name="Server-confirmed empty skills";empty.lifetime = .keepAlways;add(empty)
    }
    func testHairToolConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--hair-tool-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));XCTAssertTrue(item.label.contains("quantity 3"))
        let viewport=app.images["game-world"].frame
        item.tap();app.buttons["inventory-equip"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Use")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Hair tool deliberate one-item review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item);waitForExpectations(timeout:8)
        expectation(for:NSPredicate(format:"label CONTAINS %@","hairstyle 0"),evaluatedWith:app.images["game-world"]);waitForExpectations(timeout:5)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Hair tool after confirmed appearance refresh";result.lifetime = .keepAlways;add(result)
    }
    func testCurePotionConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--cure-use-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));XCTAssertTrue(item.label.contains("Cure Potion"))
        let world=app.images["game-world"];let viewport=world.frame
        item.tap();app.buttons["inventory-equip"].tap();XCTAssertEqual(app.buttons["quantity-confirm"].label,"Use")
        XCTAssertTrue(app.staticTexts.matching(NSPredicate(format:"label CONTAINS %@","removes cursed equipment")).firstMatch.exists)
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Cure Potion one-item confirmation";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item);waitForExpectations(timeout:8)
        expectation(for:NSPredicate(format:"label CONTAINS %@","max hp 140"),evaluatedWith:world);waitForExpectations(timeout:5)
        XCTAssertEqual(world.frame,viewport)
        let used=XCTAttachment(screenshot:XCUIScreen.main.screenshot());used.name="Cure Potion confirmed consumption and refreshed vitals";used.lifetime = .keepAlways;add(used)
        app.buttons["hud-stats"].tap()
        XCTAssertEqual(app.staticTexts["stat-strength"].label,"Power: 11")
        XCTAssertEqual(app.staticTexts["stat-intelligence"].label,"Intelligence: 22")
        let stats=XCTAttachment(screenshot:XCUIScreen.main.screenshot());stats.name="Cure Potion confirmed stat values";stats.lifetime = .keepAlways;add(stats)
    }
    func testCompletedQuestHistory() {
        app.launchArguments=["--hud-preview","--quest-journal-preview","--quest-history-failure-preview"];app.launch()
        let active=app.scrollViews["quest-journal"];XCTAssertTrue(active.waitForExistence(timeout:30))
        let viewport=app.images["game-world"].frame
        app.buttons["quest-abandon-85"].tap();XCTAssertTrue(app.buttons["quest-confirm-abandon-85"].exists)
        app.buttons["quests-completed"].tap()
        let completed=app.staticTexts["completed-quest-85"];XCTAssertTrue(completed.waitForExistence(timeout:8))
        XCTAssertFalse(app.buttons["quest-abandon-85"].exists)
        let history=XCTAttachment(screenshot:XCUIScreen.main.screenshot());history.name="Completed quest history in shared drawer";history.lifetime = .keepAlways;add(history)
        app.scrollViews["quest-history"].swipeUp()
        XCTAssertTrue(app.staticTexts["completed-quest-64000"].exists)
        let unknown=XCTAttachment(screenshot:XCUIScreen.main.screenshot());unknown.name="History scroll and unknown quest fallback";unknown.lifetime = .keepAlways;add(unknown)
        app.buttons["quests-refresh"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","unavailable"),evaluatedWith:app.staticTexts["quests-status"]);waitForExpectations(timeout:15)
        XCTAssertTrue(completed.exists)
        let failure=XCTAttachment(screenshot:XCUIScreen.main.screenshot());failure.name="Failed refresh retains completed quests";failure.lifetime = .keepAlways;add(failure)
        app.buttons["quests-active"].tap()
        XCTAssertTrue(app.staticTexts["quest-name-85"].exists);XCTAssertFalse(app.buttons["quest-confirm-abandon-85"].exists)
        XCTAssertTrue(app.staticTexts["quest-rewards-85"].label.contains("25,000 EXP"))
        XCTAssertEqual(app.images["game-world"].frame,viewport)
    }
    func testEmptyQuestHistory() {
        app.launchArguments=["--hud-preview","--quest-journal-preview","--quest-history-empty-preview"];app.launch()
        XCTAssertTrue(app.buttons["quests-completed"].waitForExistence(timeout:30));app.buttons["quests-completed"].tap()
        expectation(for:NSPredicate(format:"label == %@","No completed quests."),evaluatedWith:app.staticTexts["quests-status"]);waitForExpectations(timeout:15)
        XCTAssertFalse(app.staticTexts["completed-quest-85"].exists)
        let empty=XCTAttachment(screenshot:XCUIScreen.main.screenshot());empty.name="Confirmed empty completed history";empty.lifetime = .keepAlways;add(empty)
        app.buttons["quests-active"].tap();XCTAssertTrue(app.staticTexts["quest-name-85"].exists)
    }
    func testStatResetConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--stat-reset-preview"];app.launch()
        let first=app.buttons["inventory-item-0"]
        XCTAssertTrue(first.waitForExistence(timeout:30));first.tap();app.buttons["inventory-equip"].tap()
        XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("All stat points will be reset"))
        let prompt=XCTAttachment(screenshot:XCUIScreen.main.screenshot());prompt.name="Stat reset consumption review";prompt.lifetime = .keepAlways;add(prompt)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(first.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:first);waitForExpectations(timeout:8)
    }
    func testKnowledgeBookConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--knowledge-book-preview"];app.launch()
        let first=app.buttons["inventory-item-0"]
        XCTAssertTrue(first.waitForExistence(timeout:30));first.tap()
        app.buttons["inventory-equip"].tap()
        XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("knowledge"))
        let prompt=XCTAttachment(screenshot:XCUIScreen.main.screenshot());prompt.name="Knowledge book consumption review";prompt.lifetime = .keepAlways;add(prompt)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(first.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:first);waitForExpectations(timeout:8)
    }
    func testMedikitNamedFrontPlayerReview() {
        app.launchArguments=["--hud-preview","--item-use-preview","--medikit-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));XCTAssertTrue(item.label.contains("Medikit"));XCTAssertTrue(item.label.contains("quantity 3"))
        let world=app.images["game-world"];let viewport=world.frame
        item.tap();app.buttons["inventory-equip"].tap()
        XCTAssertEqual(app.staticTexts["front-item-use-text"].label,"Use one Medikit on Visitor?")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Medikit review names the player directly in front";review.lifetime = .keepAlways;add(review)
        app.buttons["front-item-use-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["front-item-use-accept"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item);waitForExpectations(timeout:8)
        XCTAssertEqual(world.frame,viewport);XCTAssertTrue(world.label.contains("recipient hp 40"))
        let sent=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sent.name="Confirmed Medikit count without a predicted patient heal";sent.lifetime = .keepAlways;add(sent)
    }
    func testVisualPotionConfirmedEffect() {
        app.launchArguments=["--hud-preview","--item-use-preview","--aura-potion-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));XCTAssertTrue(item.label.contains("Potion of Flames"))
        let world=app.images["game-world"];let viewport=world.frame
        item.tap();app.buttons["inventory-equip"].tap();XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("visual effect"))
        let prompt=XCTAttachment(screenshot:XCUIScreen.main.screenshot());prompt.name="Visual potion one-item review before any effect";prompt.lifetime = .keepAlways;add(prompt)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item);waitForExpectations(timeout:8)
        XCTAssertEqual(world.frame,viewport);XCTAssertTrue(app.images.matching(NSPredicate(format:"label == %@","Health 100 of 100")).firstMatch.exists)
        item.tap();XCTAssertFalse(app.buttons["inventory-equip"].isEnabled)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed synthetic potion count and original actor effect with unchanged health";result.lifetime = .keepAlways;add(result)
    }
    func testMedikitReviewCancelsOnBackground() {
        app.launchArguments=["--hud-preview","--item-use-preview","--medikit-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));item.tap();app.buttons["inventory-equip"].tap()
        XCTAssertTrue(app.buttons["front-item-use-accept"].isHittable)
        XCUIDevice.shared.press(.home);app.activate()
        XCTAssertFalse(app.buttons["front-item-use-accept"].exists);XCTAssertTrue(item.label.contains("quantity 3"))
        // Finish SpringBoard's foreground zoom before recording the HUD geometry.
        Thread.sleep(forTimeInterval:0.6)
        let resumed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());resumed.name="Returning Home discards the Medikit recipient review";resumed.lifetime = .keepAlways;add(resumed)
    }
    func testMedikitNeedsFacingPlayer() {
        app.launchArguments=["--hud-preview","--item-use-preview","--medikit-preview","--medikit-no-target-preview"];app.launch()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30));item.tap()
        XCTAssertFalse(app.buttons["inventory-equip"].isEnabled);XCTAssertFalse(app.buttons["front-item-use-accept"].exists)
        let unavailable=XCTAttachment(screenshot:XCUIScreen.main.screenshot());unavailable.name="Medikit Use unavailable without a facing player";unavailable.lifetime = .keepAlways;add(unavailable)
    }
    func testGhostBoxConfirmationAndSound() {
        app.launchArguments=["--hud-preview","--item-use-preview","--sound-box-preview"];app.launch()
        let first=app.buttons["inventory-item-0"];XCTAssertTrue(first.waitForExistence(timeout:30))
        let world=app.images["game-world"];let frame=world.frame
        XCTAssertTrue(first.label.contains("quantity 3"));XCTAssertTrue(world.label.contains("sounds 0"))
        first.tap();app.buttons["inventory-equip"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Use")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Ghost Box one-item review using original art";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(first.label.contains("quantity 3"));XCTAssertTrue(world.label.contains("sounds 0"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:first);waitForExpectations(timeout:8)
        expectation(for:NSPredicate(format:"label CONTAINS %@","sounds 1"),evaluatedWith:world);waitForExpectations(timeout:5)
        XCTAssertEqual(world.frame,frame)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Ghost Box confirmed count and original custom sound started";result.lifetime = .keepAlways;add(result)
    }
    func testFairysodaConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--fairysoda-preview"];app.launch()
        let first=app.buttons["inventory-item-0"];XCTAssertTrue(first.waitForExistence(timeout:30));XCTAssertTrue(first.label.contains("Small Fairysoda"));XCTAssertTrue(first.label.contains("quantity 3"))
        let viewport=app.images["game-world"].frame
        first.tap();app.buttons["inventory-equip"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Use")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Fairysoda explicit one-item review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(first.label.contains("quantity 3"))
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:first);waitForExpectations(timeout:8)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Fairysoda confirmed count with stable HUD";result.lifetime = .keepAlways;add(result)
    }
    func testDiscardQuantityReviewAndCancellation() {
        app.launchArguments=["--hud-preview","--transfers-preview"];app.launch()
        let bag=app.buttons["hud-bag"];XCTAssertTrue(bag.waitForExistence(timeout:30));bag.tap()
        let item=app.buttons["inventory-item-0"];XCTAssertTrue(item.waitForExistence(timeout:30))
        item.tap();let discard=app.buttons["inventory-discard"]
        XCTAssertTrue(discard.isHittable);XCTAssertTrue(app.buttons["inventory-drop"].isHittable)
        let before=XCTAttachment(screenshot:XCUIScreen.main.screenshot());before.name="Inventory discard beside accessible page tabs";before.lifetime = .keepAlways;add(before)
        discard.tap();XCTAssertEqual(app.buttons["quantity-confirm"].label,"Continue")
        app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Discard")
        XCTAssertTrue(app.staticTexts["quantity-detail"].label.contains("cannot be undone"))
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Permanent discard quantity final review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(item.label.contains("quantity 8"))
        discard.tap();app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 6"),evaluatedWith:item);waitForExpectations(timeout:5)
    }
    func testNamedServerMessagesAcrossChannels() {
        app.launchArguments=["--hud-preview","--chat-preview","--server-chat-preview"];app.launch()
        let history=app.textViews["chat-history"];XCTAssertTrue(history.waitForExistence(timeout:30))
        for name in ["local","guild","party"] {
            app.buttons["chat-"+name].tap()
            let text=history.value as? String ?? ""
            XCTAssertFalse(text.contains("Guide: The market will close shortly."))
            XCTAssertTrue(text.contains("Moderator: Please keep the entrance clear."))
            XCTAssertTrue(text.contains("Server: World maintenance has finished."))
        }
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Named server messages remain visible in Party without membership";shot.lifetime = .keepAlways;add(shot)
        app.buttons["chat-guides"].tap()
        XCTAssertTrue((history.value as? String ?? "").contains("Guide: The market will close shortly."))
        XCTAssertFalse(app.buttons["chat-send"].isEnabled)
        XCTAssertFalse(app.textFields["chat-message"].isEnabled)
        let guide=XCTAttachment(screenshot:XCUIScreen.main.screenshot());guide.name="Received Guide message stays private and does not grant send permission";guide.lifetime = .keepAlways;add(guide)
    }
    func testExperienceItemConfirmation() {
        app.launchArguments=["--hud-preview","--item-use-preview","--experience-use-preview"];app.launch()
        let first=app.buttons["inventory-item-0"];XCTAssertTrue(first.waitForExistence(timeout:30));XCTAssertTrue(first.label.contains("quantity 3"))
        let viewport=app.images["game-world"].frame
        let before=app.buttons["hud-tnl"].value as? String
        first.tap();app.buttons["inventory-equip"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Use")
        let confirm=XCTAttachment(screenshot:XCUIScreen.main.screenshot());confirm.name="EXP item requires explicit one-item confirmation";confirm.lifetime = .keepAlways;add(confirm)
        app.buttons["quantity-cancel"].tap();XCTAssertTrue(first.label.contains("quantity 3"));XCTAssertEqual(app.buttons["hud-tnl"].value as? String,before)
        app.buttons["inventory-equip"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:first);waitForExpectations(timeout:8)
        XCTAssertNotEqual(app.buttons["hud-tnl"].value as? String,before)
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed consumption with independent EXP refresh";result.lifetime = .keepAlways;add(result)
    }

    func testItemDropConfirmation() {
        app.launchArguments=["--hud-preview","--transfers-preview"]
        app.launch()
        let first=app.buttons["inventory-item-0"]
        XCTAssertTrue(first.waitForExistence(timeout:30))
        let viewport=app.images["game-world"].frame
        XCTAssertTrue(first.label.contains("quantity 8"))
        first.tap();app.buttons["inventory-drop"].tap()
        XCTAssertTrue(app.otherElements["item-quantity-dialog"].exists)
        let quantity=app.textFields["item-quantity"]
        quantity.tap();quantity.typeText(XCUIKeyboardKey.delete.rawValue+"1")
        XCTAssertTrue(app.buttons["quantity-confirm"].isHittable)
        let keyboard=XCTAttachment(screenshot:XCUIScreen.main.screenshot());keyboard.name="Drop quantity with number pad";keyboard.lifetime = .keepAlways;add(keyboard)
        app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap()
        XCTAssertEqual(app.buttons["quantity-confirm"].label,"Drop")
        let review=XCTAttachment(screenshot:XCUIScreen.main.screenshot());review.name="Explicit item drop quantity and review";review.lifetime = .keepAlways;add(review)
        app.buttons["quantity-cancel"].tap()
        XCTAssertTrue(first.label.contains("quantity 8"))
        app.buttons["inventory-drop"].tap();app.buttons["quantity-plus"].tap()
        app.buttons["quantity-confirm"].tap();app.buttons["quantity-confirm"].tap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 6"),evaluatedWith:first)
        waitForExpectations(timeout:8)
        XCTAssertTrue(app.staticTexts["hud-notice"].label.contains("Dropped 2"))
        XCTAssertEqual(app.images["game-world"].frame,viewport)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed drop updates inventory and ground";result.lifetime = .keepAlways;add(result)
    }

    func testTradingOfferRevisionAndCompletion() {
        app.launchArguments=["--hud-preview","--transfers-preview","--trade-invitation-preview","--trade-revision-preview"]
        app.launch()
        let trade=app.otherElements["player-trade"]
        XCTAssertTrue(trade.waitForExistence(timeout:30))
        XCTAssertTrue(app.staticTexts["trade-title"].label.contains("Visitor"))
        let viewport=app.images["game-world"].frame
        let invitation=XCTAttachment(screenshot:XCUIScreen.main.screenshot());invitation.name="Trade invitation with accept and decline";invitation.lifetime = .keepAlways;add(invitation)
        app.buttons["trade-agree"].tap()
        XCTAssertTrue(app.buttons["trade-add"].waitForExistence(timeout:5))
        app.buttons["trade-add"].tap()
        XCTAssertLessThanOrEqual(app.scrollViews["trade-inventory-grid"].frame.maxY,app.staticTexts["trade-status"].frame.minY)
        let picker=XCTAttachment(screenshot:XCUIScreen.main.screenshot());picker.name="Trade inventory picker";picker.lifetime = .keepAlways;add(picker)
        app.buttons["trade-inventory-item-0"].tap()
        app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap()
        let quantity=XCTAttachment(screenshot:XCUIScreen.main.screenshot());quantity.name="Offer quantity and explicit review";quantity.lifetime = .keepAlways;add(quantity)
        app.buttons["quantity-confirm"].tap()
        let offered=app.buttons["trade-own-item-0"]
        XCTAssertTrue(offered.waitForExistence(timeout:5))
        XCTAssertTrue(offered.label.contains("2"))
        offered.tap();XCTAssertTrue(app.buttons["trade-remove"].isEnabled)
        app.buttons["trade-remove"].tap()
        XCTAssertFalse(offered.exists)
        app.buttons["trade-add"].tap();app.buttons["trade-inventory-item-0"].tap()
        app.buttons["quantity-plus"].tap();app.buttons["quantity-confirm"].tap();app.buttons["quantity-confirm"].tap()
        XCTAssertTrue(offered.waitForExistence(timeout:5))
        let offers=XCTAttachment(screenshot:XCUIScreen.main.screenshot());offers.name="Separate trade offers with original item icons";offers.lifetime = .keepAlways;add(offers)
        app.buttons["trade-agree"].tap()
        expectation(for:NSPredicate(format:"label == %@","Review trade"),evaluatedWith:app.buttons["trade-agree"])
        waitForExpectations(timeout:5)
        app.buttons["trade-agree"].tap()
        XCTAssertEqual(app.buttons["trade-agree"].label,"Confirm trade")
        let final=XCTAttachment(screenshot:XCUIScreen.main.screenshot());final.name="Final review of exact exchange";final.lifetime = .keepAlways;add(final)
        app.buttons["trade-cancel"].tap()
        XCTAssertEqual(app.buttons["trade-add"].label,"Change offer")
        app.buttons["trade-add"].tap()
        expectation(for:NSPredicate(format:"label == %@","Accept offer"),evaluatedWith:app.buttons["trade-agree"])
        waitForExpectations(timeout:5)
        app.buttons["trade-agree"].tap()
        expectation(for:NSPredicate(format:"label == %@","Review trade"),evaluatedWith:app.buttons["trade-agree"])
        waitForExpectations(timeout:5)
        app.buttons["trade-agree"].tap();app.buttons["trade-agree"].tap()
        XCTAssertTrue(app.staticTexts["trade-status"].label.contains("Offer changed"))
        XCTAssertEqual(app.buttons["trade-agree"].label,"Accept offer")
        app.buttons["trade-agree"].tap()
        expectation(for:NSPredicate(format:"label == %@","Review trade"),evaluatedWith:app.buttons["trade-agree"])
        waitForExpectations(timeout:5)
        app.buttons["trade-agree"].tap();app.buttons["trade-agree"].tap()
        expectation(for:NSPredicate(format:"label == %@","Trade completed."),evaluatedWith:app.staticTexts["trade-status"])
        waitForExpectations(timeout:5)
        let complete=XCTAttachment(screenshot:XCUIScreen.main.screenshot());complete.name="Trade confirmed complete";complete.lifetime = .keepAlways;add(complete)
        app.buttons["trade-cancel"].tap();XCTAssertFalse(trade.exists)
        XCTAssertTrue(app.buttons["inventory-item-0"].label.contains("quantity 6"))
        XCTAssertEqual(app.images["game-world"].frame,viewport)
    }

    func testTradingRequestAndCancellation() {
        app.launchArguments=["--hud-preview","--transfers-preview","--trade-outgoing-preview"]
        app.launch()
        let request=app.buttons["player-trade"]
        XCTAssertTrue(request.waitForExistence(timeout:30));XCTAssertTrue(request.isEnabled)
        let options=XCTAttachment(screenshot:XCUIScreen.main.screenshot());options.name="Player options with enabled Trade";options.lifetime = .keepAlways;add(options)
        request.tap()
        let trade=app.otherElements["player-trade"]
        XCTAssertTrue(trade.waitForExistence(timeout:5))
        XCTAssertTrue(app.buttons["trade-add"].waitForExistence(timeout:5))
        app.buttons["trade-cancel"].tap();XCTAssertFalse(trade.exists)
        XCTAssertTrue(app.buttons["inventory-item-0"].label.contains("quantity 8"))
        app.terminate();app.launchArguments=["--hud-preview","--transfers-preview","--trade-invitation-preview"];app.launch()
        XCTAssertTrue(trade.waitForExistence(timeout:30));app.buttons["trade-cancel"].tap()
        XCTAssertFalse(trade.exists);XCTAssertTrue(app.buttons["inventory-item-0"].label.contains("quantity 8"))
    }

    func testStatPulseSurvivesWalkingUpdates() {
        app.launchArguments=["--hud-preview","--stats-preview","--stat-pulse-check"]
        app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Stat pulse checks passed"),evaluatedWith:world)
        waitForExpectations(timeout:15)
        app.buttons["hud-stats"].tap()
        XCTAssertTrue(app.buttons["train-strength"].isEnabled)
        let first=XCTAttachment(screenshot:XCUIScreen.main.screenshot());first.name="Shared Stats and triangle pulse after walking updates";first.lifetime = .keepAlways;add(first)
    }

    func testStatTraining() {
        app.launchArguments=["--hud-preview","--stats-preview"]
        app.launch()
        XCTAssertTrue((app.buttons["hud-stats"].value as? String ?? "").contains("3 unspent stat points"))
        XCTAssertTrue(app.buttons["hud-stats"].waitForExistence(timeout:20))
        let border=XCTAttachment(screenshot:XCUIScreen.main.screenshot());border.name="Unspent points outline on closed Stats";border.lifetime = .keepAlways;add(border)
        app.buttons["hud-stats"].tap()
        let table=app.scrollViews["character-stats"]
        let attributes=app.otherElements["attribute-stats-table"]
        let derivedTable=app.otherElements["derived-stats-table"]
        XCTAssertTrue(attributes.exists)
        XCTAssertTrue(derivedTable.exists)
        XCTAssertGreaterThan(derivedTable.frame.minY,attributes.frame.maxY+20)
        XCTAssertFalse(app.staticTexts["training-message"].exists)
        for id in ["stat-level","stat-experience","stat-stat points","stat-skill points"] {
            XCTAssertLessThanOrEqual(app.staticTexts[id].frame.maxY,table.frame.minY-4)
        }
        XCTAssertFalse(app.staticTexts["Preview"].exists)
        XCTAssertLessThanOrEqual(app.staticTexts["stat-strength"].frame.minY,attributes.frame.minY+30)
        for (id,name) in [("strength","Power"),("intelligence","Defense"),("wisdom","Accuracy"),
                          ("agility","Dexterity"),("constitution","Vitality"),("charisma","Aura")] {
            XCTAssertTrue(app.staticTexts["stat-"+id].label.hasPrefix(name+":"))
            XCTAssertEqual(app.buttons["train-"+id].label,"Increase "+name)
        }
        XCTAssertTrue(app.staticTexts["stat-stat points"].label.contains("3"))
        XCTAssertTrue(app.staticTexts["stat-skill points"].label.contains("14"))
        let top=XCTAttachment(screenshot:XCUIScreen.main.screenshot());top.name="Stat point balances";top.lifetime = .keepAlways;add(top)
        let plus=app.buttons["train-strength"]
        for _ in 0..<8 {
            if plus.isHittable { break }
            table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.8)).press(forDuration:0.1,
                thenDragTo:table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.45)),withVelocity:.slow,thenHoldForDuration:0.1)
        }
        XCTAssertTrue(plus.isHittable)
        let intelligence=app.buttons["train-intelligence"]
        XCTAssertEqual(plus.frame.minY,intelligence.frame.minY,accuracy:1)
        XCTAssertLessThanOrEqual(plus.frame.maxX,intelligence.frame.minX)
        XCTAssertGreaterThanOrEqual(plus.frame.width,44)
        XCTAssertGreaterThanOrEqual(intelligence.frame.height,44)
        let controls=XCTAttachment(screenshot:XCUIScreen.main.screenshot());controls.name="Attribute increase controls";controls.lifetime = .keepAlways;add(controls)
        plus.tap()
        let cancel=app.buttons["cancel-stat-training"]
        XCTAssertTrue(cancel.waitForExistence(timeout:3))
        XCTAssertTrue(app.staticTexts["training-message"].label.contains("Spend 1 stat point on Power?"))
        XCTAssertTrue(app.staticTexts["training-message"].label.contains("11 → 12"))
        let confirmation=XCTAttachment(screenshot:XCUIScreen.main.screenshot());confirmation.name="Confirm one Power point";confirmation.lifetime = .keepAlways;add(confirmation)
        cancel.tap()
        XCTAssertTrue(app.staticTexts["stat-stat points"].label.contains("3"))
        XCTAssertTrue(app.staticTexts["stat-strength"].label.contains("11"))
        for _ in 0..<8 {
            if plus.isHittable { break }
            table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.8)).press(forDuration:0.1,
                thenDragTo:table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.45)),withVelocity:.slow,thenHoldForDuration:0.1)
        }
        plus.tap();app.buttons["confirm-stat-training"].tap()
        let notice=app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.label.contains("Training"))
        XCTAssertFalse(app.staticTexts["training-message"].exists)
        XCTAssertTrue(app.staticTexts["stat-strength"].label.contains("11"))
        XCTAssertFalse(plus.isEnabled)
        expectation(for:NSPredicate(format:"label CONTAINS %@","Strength increased"),evaluatedWith:notice)
        waitForExpectations(timeout:5)
        XCTAssertFalse(app.staticTexts["training-message"].exists)
        XCTAssertLessThanOrEqual(notice.frame.maxY,app.otherElements["hud-drawer"].frame.minY)
        XCTAssertTrue(app.staticTexts["stat-stat points"].label.contains("2"))
        XCTAssertTrue((app.buttons["hud-stats"].value as? String ?? "").contains("2 unspent stat points"))
        XCTAssertTrue(app.staticTexts["stat-skill points"].label.contains("14"))
        XCTAssertTrue(app.staticTexts["stat-strength"].label.contains("12"))
        let after=XCTAttachment(screenshot:XCUIScreen.main.screenshot());after.name="Confirmed Strength allocation";after.lifetime = .keepAlways;add(after)
        XCTAssertTrue(notice.waitForNonExistence(timeout:7))
        for _ in 0..<8 {
            let target=app.buttons["train-constitution"]
            if target.isHittable && target.frame.maxY<=table.frame.maxY-4 { break }
            table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.75)).press(forDuration:0.1,
                thenDragTo:table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5)),withVelocity:.slow,thenHoldForDuration:0.1)
        }
        XCTAssertTrue(app.buttons["train-constitution"].isHittable)
        XCTAssertTrue(app.buttons["train-charisma"].isHittable)
        XCTAssertLessThanOrEqual(app.buttons["train-constitution"].frame.maxY,table.frame.maxY-4)
        let lower=XCTAttachment(screenshot:XCUIScreen.main.screenshot());lower.name="Paired lower attributes";lower.lifetime = .keepAlways;add(lower)
        table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.75)).press(forDuration:0.1,
            thenDragTo:table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.35)),withVelocity:.slow,thenHoldForDuration:0.1)
        XCTAssertTrue(app.staticTexts["Vitals & combat"].isHittable)
        XCTAssertGreaterThan(derivedTable.frame.minY,attributes.frame.maxY+20)
        let sections=XCTAttachment(screenshot:XCUIScreen.main.screenshot());sections.name="Separate Attributes and Vitals tables";sections.lifetime = .keepAlways;add(sections)
        app.terminate();app.launchArguments=["--hud-preview","--stats-preview","--no-stat-points"];app.launch()
        XCTAssertTrue(app.buttons["hud-stats"].waitForExistence(timeout:20));app.buttons["hud-stats"].tap()
        XCTAssertTrue(app.staticTexts["stat-stat points"].label.contains("0"))
        XCTAssertFalse((app.buttons["hud-stats"].value as? String ?? "").contains("unspent"))
        for name in ["strength","intelligence","wisdom","agility","constitution","charisma"] {
            XCTAssertFalse(app.buttons["train-"+name].isEnabled)
        }
        let zero=XCTAttachment(screenshot:XCUIScreen.main.screenshot());zero.name="No stat-point outline at zero balance";zero.lifetime = .keepAlways;add(zero)
        for _ in 0..<6 {
            if app.staticTexts["stat-armor"].isHittable { break }
            table.swipeUp()
        }
        XCTAssertTrue(app.staticTexts["stat-armor"].isHittable)
        XCTAssertTrue(app.staticTexts["stat-stat points"].isHittable)
        let derived=XCTAttachment(screenshot:XCUIScreen.main.screenshot());derived.name="Paired vitals and derived stats";derived.lifetime = .keepAlways;add(derived)
    }

    func testNearbyPlayersAndWireframeMap() {
        app.launchArguments=["--hud-preview","--map-overview-preview","--stats-preview"]
        app.launch()
        let map=app.buttons["hud-map"],players=app.buttons["hud-players"]
        XCTAssertTrue(map.waitForExistence(timeout:30))
        XCTAssertGreaterThanOrEqual(map.frame.height,44)
        XCTAssertGreaterThanOrEqual(players.frame.height,44)
        XCTAssertLessThan(players.frame.maxX,map.frame.minX)
        for id in ["hud-bag","hud-quests","hud-stats","hud-chat","hud-skills","hud-players","hud-map"] {
            let frame=app.buttons[id].frame
            XCTAssertGreaterThanOrEqual(frame.minX,10,"Left wood rail must not cover \(id)")
            XCTAssertLessThanOrEqual(frame.maxX,app.frame.width-10,"Right wood rail must not cover \(id)")
            XCTAssertGreaterThanOrEqual(frame.width,44)
        }
        let world=app.images["game-world"],viewport=world.frame
        world.pinch(withScale:1.3,velocity:1)
        world.coordinate(withNormalizedOffset:CGVector(dx:0.45,dy:0.5)).press(forDuration:0.1,
            thenDragTo:world.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.55)))
        let originalView=world.value as? String ?? ""
        let originalFocus=originalView.components(separatedBy:"Focus ").last ?? ""
        XCTAssertTrue(originalView.contains("panned"))
        let closed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());closed.name="Sword silhouette recess and two footer actions";closed.lifetime = .keepAlways;add(closed)
        map.tap()
        let grid=app.otherElements["map-grid"]
        XCTAssertTrue(grid.waitForExistence(timeout:5))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Textured terrain"),evaluatedWith:grid)
        waitForExpectations(timeout:20)
        XCTAssertTrue(grid.label.contains("1 nearby players, 1 creatures, 1 NPCs, 2 resource locations"))
        XCTAssertTrue(grid.label.contains("Rendered sprites: 2 players, 2 NPCs"))
        XCTAssertTrue((grid.value as? String ?? "").hasPrefix(String(format:"Zoom %.2f×",Double(originalView.split(separator:" ")[1].replacingOccurrences(of:"×",with:"")) ?? 0)),"Opening Map must keep the current world scale")
        XCTAssertTrue((grid.value as? String ?? "").contains("Focus "+originalFocus),"Opening Map must keep the displayed camera")
        XCTAssertEqual(world.value as? String,originalView)
        XCTAssertEqual(world.frame,viewport)
        let opened=XCTAttachment(screenshot:XCUIScreen.main.screenshot());opened.name="Map opened at unchanged gameplay view";opened.lifetime = .keepAlways;add(opened)
        grid.pinch(withScale:3,velocity:1)
        XCTAssertFalse((grid.value as? String ?? "").hasPrefix("Zoom 1.00×"))
        let zoom=XCTAttachment(screenshot:XCUIScreen.main.screenshot());zoom.name="Zoomed wireframe map and entity markers";zoom.lifetime = .keepAlways;add(zoom)
        let source=grid.coordinate(withNormalizedOffset:CGVector(dx:0.4,dy:0.5))
        source.press(forDuration:0.1,thenDragTo:grid.coordinate(withNormalizedOffset:CGVector(dx:0.6,dy:0.6)))
        XCTAssertFalse(app.buttons["map-fit"].exists)
        grid.pinch(withScale:0.1,velocity:-1)
        let full=XCTAttachment(screenshot:XCUIScreen.main.screenshot());full.name="Bounded zoomed-out wireframe";full.lifetime = .keepAlways;add(full)
        let retainedMapView=grid.value as? String ?? ""
        let retainedMapFocus=retainedMapView.components(separatedBy:"Focus ").last ?? ""
        let retainedMapZoom=retainedMapView.split(separator:" ")[1]
        players.tap()
        XCTAssertFalse(grid.exists)
        XCTAssertTrue((world.value as? String ?? "").contains("Focus "+retainedMapFocus),"Closing Map must retain the inspected camera")
        let visitor=app.buttons["nearby-player-2"]
        XCTAssertTrue(visitor.waitForExistence(timeout:5))
        XCTAssertFalse(app.buttons["nearby-player-1"].exists)
        let list=XCTAttachment(screenshot:XCUIScreen.main.screenshot());list.name="Nearby players list";list.lifetime = .keepAlways;add(list)
        visitor.tap()
        XCTAssertEqual(app.buttons["hud-paperdoll"].value as? String,"Open")
        XCTAssertTrue(app.images["paperdoll-slot-Weapon"].waitForExistence(timeout:5))
        XCTAssertEqual(world.frame,viewport)
        players.tap();app.buttons["Attack"].tap()
        XCTAssertFalse(visitor.exists)
        XCTAssertTrue(app.staticTexts["No other players nearby."].exists)
        map.tap()
        XCTAssertTrue(grid.label.contains("0 nearby players"))
        XCTAssertTrue((grid.value as? String ?? "").hasPrefix("Zoom "+retainedMapZoom),"Reopening Map must retain the last map zoom")
        expectation(for:NSPredicate(format:"label CONTAINS %@","Rendered sprites: 1 players, 2 NPCs"),evaluatedWith:grid)
        waitForExpectations(timeout:10)
        map.tap();XCTAssertFalse(grid.exists)
        XCTAssertEqual(world.frame,viewport)
    }

    func testSharedZoomLimitsAndMapAttackFollow() {
        app.launchArguments=["--hud-preview","--map-overview-preview"]
        app.launch()
        let world=app.images["game-world"],map=app.buttons["hud-map"],attack=app.buttons["Attack"]
        XCTAssertTrue(map.waitForExistence(timeout:30))
        let viewport=world.frame
        for _ in 0..<3 { world.pinch(withScale:0.1,velocity:-1) }
        XCTAssertTrue((world.value as? String ?? "").hasPrefix("Zoom 0.25×"))
        let regular=XCTAttachment(screenshot:XCUIScreen.main.screenshot());regular.name="Gameplay at shared minimum zoom";regular.lifetime = .keepAlways;add(regular)
        map.tap()
        let grid=app.otherElements["map-grid"]
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Zoom 0.25×"),evaluatedWith:grid)
        waitForExpectations(timeout:15)
        XCTAssertFalse(app.buttons["map-fit"].exists)
        let legend=app.staticTexts["map-legend"]
        XCTAssertTrue(legend.label.contains("You: 8, 9"))
        grid.pinch(withScale:0.1,velocity:-1)
        XCTAssertTrue((grid.value as? String ?? "").hasPrefix("Zoom 0.25×"))
        let minimum=XCTAttachment(screenshot:XCUIScreen.main.screenshot());minimum.name="Map at shared minimum zoom without Fit";minimum.lifetime = .keepAlways;add(minimum)
        for _ in 0..<3 { grid.pinch(withScale:5,velocity:1) }
        XCTAssertTrue((grid.value as? String ?? "").hasPrefix("Zoom 2.50×"))
        grid.coordinate(withNormalizedOffset:CGVector(dx:0.4,dy:0.5)).press(forDuration:0.1,
            thenDragTo:grid.coordinate(withNormalizedOffset:CGVector(dx:0.65,dy:0.6)))
        XCTAssertTrue((grid.value as? String ?? "").contains("Camera panned"))
        attack.tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","Camera centered · Focus 8.00, 9.00"),evaluatedWith:grid)
        waitForExpectations(timeout:15)
        XCTAssertTrue((grid.value as? String ?? "").hasPrefix("Zoom 2.50×"),"Attack preserves map magnification")
        // Use the current facing so this checks a step, rather than the
        // intentional turn-only window on a short direction change.
        app.buttons["Move southwest"].press(forDuration:0.5)
        XCTAssertFalse(legend.label.contains("You: 8, 9"),"Legend must follow authoritative character coordinates")
        let followed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());followed.name="Map camera follows character after Attack";followed.lifetime = .keepAlways;add(followed)
        XCTAssertTrue((grid.value as? String ?? "").contains("Camera centered"))
        let coordinates=legend.label.components(separatedBy:"\n")[0].replacingOccurrences(of:"You: ",with:"").components(separatedBy:", ")
        if coordinates.count==2,let x=Double(coordinates[0]),let y=Double(coordinates[1]) {
            XCTAssertTrue((grid.value as? String ?? "").contains(String(format:"Focus %.2f, %.2f",x,y)))
        } else { XCTFail("Missing character coordinates") }
        XCTAssertEqual(world.frame,viewport)
        map.tap()
        XCTAssertTrue((world.value as? String ?? "").hasPrefix("Zoom 0.25×"),"Map inspection preserves normal gameplay zoom")
        for _ in 0..<3 { world.pinch(withScale:5,velocity:1) }
        XCTAssertTrue((world.value as? String ?? "").hasPrefix("Zoom 2.50×"))
    }

    func testMapMarkerRefreshAllocations() {
        app.launchArguments=["--hud-preview","--map-overview-preview","--map-inspection-preview","--verify-map-marker-refresh"]
        app.launch()
        let map=app.buttons["hud-map"]
        XCTAssertTrue(map.waitForExistence(timeout:30));map.tap()
        let result=app.images["hud-status-0"]
        expectation(for:NSPredicate(format:"value CONTAINS %@","Marker allocation check passed"),evaluatedWith:result)
        waitForExpectations(timeout:20)
        print(result.value as? String ?? "Missing allocation measurement")
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Map refresh allocation verification";image.lifetime = .keepAlways;add(image)
    }

    func testMapMarkerInspection() {
        app.launchArguments=["--hud-preview","--map-overview-preview","--map-inspection-preview"]
        app.launch()
        let map=app.buttons["hud-map"]
        XCTAssertTrue(map.waitForExistence(timeout:30));map.tap()
        let grid=app.otherElements["map-grid"]
        expectation(for:NSPredicate(format:"value CONTAINS %@","Textured terrain"),evaluatedWith:grid)
        waitForExpectations(timeout:20)
        let world=app.images["game-world"],viewport=world.frame
        XCTAssertFalse(app.buttons["map-fit"].exists)
        func tapMarker(_ id:String) {
            let frame=app.buttons["map-marker-"+id].frame
            grid.coordinate(withNormalizedOffset:CGVector(dx:0,dy:0)).withOffset(CGVector(dx:frame.midX-grid.frame.minX,dy:frame.midY-grid.frame.minY)).tap()
        }
        let goat=app.buttons["map-marker-npc-1"]
        XCTAssertTrue(goat.exists)
        XCTAssertGreaterThanOrEqual(goat.frame.width,44)
        XCTAssertGreaterThanOrEqual(goat.frame.height,43.99)
        tapMarker("npc-1")
        let inspector=app.otherElements["map-inspection"]
        XCTAssertTrue(inspector.waitForExistence(timeout:3))
        XCTAssertFalse(inspector.frame.contains(CGPoint(x:goat.frame.midX,y:goat.frame.midY)),"Details must leave the selected marker visible")
        XCTAssertTrue(app.otherElements["map-detail-npc-1"].label.contains("Goat"))
        XCTAssertTrue(app.otherElements["map-detail-npc-2"].label.contains("Creative Caroline"))
        XCTAssertTrue(app.staticTexts["2 nearby markers"].exists)
        let overlap=XCTAttachment(screenshot:XCUIScreen.main.screenshot());overlap.name="Overlapping named map markers";overlap.lifetime = .keepAlways;add(overlap)
        app.buttons["map-inspection-close"].tap()
        XCTAssertFalse(inspector.exists)
        // Enlarged artwork must respond near the tile edge, beyond the old
        // fixed-radius target, without choosing an adjacent marker's padding.
        XCTAssertGreaterThan(goat.frame.width,44)
        goat.coordinate(withNormalizedOffset:CGVector(dx:0.08,dy:0.5)).tap()
        XCTAssertTrue(app.otherElements["map-detail-npc-1"].label.contains("Goat"))
        app.buttons["map-inspection-close"].tap()
        tapMarker("resource-200")
        XCTAssertTrue(app.otherElements["map-detail-resource-200"].label.contains("Ore node"))
        XCTAssertTrue(app.otherElements["map-detail-resource-200"].label.contains("Reported: 0"))
        let ore=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ore.name="Reported zero ore marker details";ore.lifetime = .keepAlways;add(ore)
        grid.coordinate(withNormalizedOffset:CGVector(dx:0.97,dy:0.95)).tap()
        XCTAssertFalse(inspector.exists,"An empty-map tap must dismiss details")
        tapMarker("exit-0")
        XCTAssertTrue(app.otherElements["map-detail-exit-0"].label.contains("Exit to Club VV Entry"))
        let exit=XCTAttachment(screenshot:XCUIScreen.main.screenshot());exit.name="Known exit destination";exit.lifetime = .keepAlways;add(exit)
        map.tap();map.tap()
        XCTAssertFalse(inspector.exists)
        let start=goat.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5))
        start.press(forDuration:0.1,thenDragTo:start.withOffset(CGVector(dx:35,dy:20)))
        XCTAssertFalse(inspector.exists,"Dragging from a marker must pan without opening details")
        map.tap();map.tap()
        tapMarker("player-2")
        XCTAssertTrue(app.otherElements["map-detail-player-2"].label.contains("Visitor"))
        app.buttons["Attack"].tap()
        XCTAssertFalse(inspector.exists,"Removing a selected player must clear stale details")
        XCTAssertFalse(app.buttons["map-marker-player-2"].exists)
        expectation(for:NSPredicate(format:"label CONTAINS %@","Rendered sprites: 1 players, 2 NPCs"),evaluatedWith:grid)
        waitForExpectations(timeout:10)
        XCTAssertEqual(world.frame,viewport)
        map.tap();XCTAssertFalse(grid.exists)
        map.tap();XCTAssertFalse(inspector.exists)
        let refreshed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());refreshed.name="Small map markers and quieter grid";refreshed.lifetime = .keepAlways;add(refreshed)
    }

    func testHudNoticePlacementAndCompletion() {
        app.launchArguments=["--hud-preview","--equipment-preview","--stats-preview","--hud-feedback-preview"]
        app.launch()
        let weapon=app.images["paperdoll-slot-Weapon"]
        XCTAssertTrue(weapon.waitForExistence(timeout:20))
        let world=app.images["game-world"]
        let worldFrame=world.frame
        let drawer=app.otherElements["hud-drawer"]
        let notice=app.staticTexts["hud-notice"]
        app.buttons["Attack"].tap()
        XCTAssertTrue(notice.waitForExistence(timeout:3))
        XCTAssertTrue(notice.label.contains("unconfirmed"))
        XCTAssertLessThanOrEqual(notice.frame.maxY,drawer.frame.minY)
        XCTAssertGreaterThanOrEqual(notice.frame.minY,world.frame.minY)
        let long=XCTAttachment(screenshot:XCUIScreen.main.screenshot());long.name="Notice above Paperdoll and stronger arrows";long.lifetime = .keepAlways;add(long)
        weapon.doubleTap()
        XCTAssertTrue(notice.label.contains("Updating equipment"))
        XCTAssertLessThanOrEqual(notice.frame.maxY,drawer.frame.minY)
        XCTAssertTrue(notice.waitForNonExistence(timeout:6))
        XCTAssertTrue(weapon.label.contains("Empty"))
        XCTAssertEqual(world.frame,worldFrame)
        let finished=XCTAttachment(screenshot:XCUIScreen.main.screenshot());finished.name="Confirmed equipment clears pending notice";finished.lifetime = .keepAlways;add(finished)
        app.buttons["hud-paperdoll"].tap()
        app.buttons["Attack"].tap()
        XCTAssertTrue(notice.waitForExistence(timeout:3))
        XCTAssertLessThanOrEqual(notice.frame.maxY,app.buttons["Move northwest"].frame.minY)
        XCTAssertEqual(world.frame,worldFrame)
        let collapsed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());collapsed.name="Notice above controls with drawers closed";collapsed.lifetime = .keepAlways;add(collapsed)
    }

    func testCharacterAttributes() {
        app.launchArguments=["--hud-preview","--stats-preview"]
        app.launch()
        let stats=app.buttons["hud-stats"]
        XCTAssertTrue(stats.waitForExistence(timeout:20));stats.tap()
        XCTAssertTrue(app.staticTexts["stat-stamina"].label.contains("60 / 100"))
        XCTAssertTrue(app.staticTexts["stat-strength"].label.contains("11"))
        let top=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        top.name="Character stats top";top.lifetime = .keepAlways;add(top)
        let table=app.scrollViews["character-stats"]
        table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.85)).press(forDuration:0.1,
            thenDragTo:table.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.25)),withVelocity:.slow,thenHoldForDuration:0.1)
        let middle=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        middle.name="Character stats middle";middle.lifetime = .keepAlways;add(middle)
        table.swipeUp()
        XCTAssertTrue(app.staticTexts["stat-armor"].isHittable)
        XCTAssertTrue(app.staticTexts["stat-armor"].label.contains("505"))
        XCTAssertTrue(app.staticTexts["stat-charisma"].label.contains("0"))
        let bottom=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        bottom.name="Character stats bottom";bottom.lifetime = .keepAlways;add(bottom)
    }

    func testHealingItemUse() {
        app.launchArguments=["--hud-preview","--item-use-preview"]
        app.launch()
        let item=app.buttons["inventory-item-0"]
        XCTAssertTrue(item.waitForExistence(timeout:20))
        item.tap()
        let use=app.buttons["inventory-equip"]
        XCTAssertEqual(use.label,"Use selected item")
        let before=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        before.name="Healing item selected";before.lifetime = .keepAlways;add(before)
        use.tap()
        XCTAssertFalse(use.isEnabled)
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item)
        waitForExpectations(timeout:5)
        item.doubleTap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 1"),evaluatedWith:item)
        waitForExpectations(timeout:5)
        let after=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        after.name="Healing item used";after.lifetime = .keepAlways;add(after)
    }

    func testAppearanceItemUse() {
        for (flag,expected) in [("--hair-dye-preview","hair color 4"),("--melt-use-preview","skin 7")] {
            app.launchArguments=["--hud-preview","--item-use-preview",flag]
            app.launch()
            let item=app.buttons["inventory-item-0"]
            XCTAssertTrue(item.waitForExistence(timeout:20))
            let world=app.images["game-world"]
            let viewport=world.frame
            item.tap()
            let use=app.buttons["inventory-equip"]
            XCTAssertEqual(use.label,"Use selected item")
            let before=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
            before.name=flag+" selected";before.lifetime = .keepAlways;add(before)
            use.tap()
            XCTAssertFalse(use.isEnabled)
            expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 2"),evaluatedWith:item)
            waitForExpectations(timeout:5)
            XCTAssertTrue(world.label.contains(expected))
            XCTAssertEqual(world.frame,viewport)
            let after=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
            after.name=flag+" confirmed";after.lifetime = .keepAlways;add(after)
            app.terminate()
        }
    }

    func testTeleportItemUse() {
        app.launchArguments=["--hud-preview","--item-use-preview","--teleport-item-preview"]
        app.launch()
        let item=app.buttons["inventory-item-0"]
        XCTAssertTrue(item.waitForExistence(timeout:20))
        item.doubleTap()
        let world=app.images["game-world"]
        expectation(for:NSPredicate(format:"label CONTAINS %@","map 15"),evaluatedWith:world)
        waitForExpectations(timeout:10)
        XCTAssertTrue(item.label.contains("quantity 2"))
        let after=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        after.name="Teleport scroll confirmed arrival";after.lifetime = .keepAlways;add(after)
    }

    func testMapNamePopup() {
        app.launchArguments=["--hud-preview","--map-entry-preview"]
        app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:20))
        let viewport=world.frame
        app.buttons["Attack"].tap()
        let popup=app.staticTexts["map-name-popup"]
        XCTAssertTrue(popup.waitForExistence(timeout:3))
        XCTAssertEqual(popup.label,"Aeven")
        XCTAssertGreaterThanOrEqual(popup.frame.minY,world.frame.minY)
        XCTAssertLessThan(popup.frame.maxY,world.frame.minY+100)
        XCTAssertEqual(world.frame,viewport)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Map name below status bars";image.lifetime = .keepAlways;add(image)
        // Ordinary callbacks for the same entry must not keep restarting the popup.
        app.buttons["Move northeast"].tap()
        XCTAssertTrue(popup.waitForNonExistence(timeout:7))
        app.buttons["Attack"].tap()
        XCTAssertTrue(popup.waitForExistence(timeout:3),"Re-entering the same named map announces it again")
    }

    func testTransportSelection() {
        app.launchArguments=["--hud-preview","--transport-preview"]
        app.launch()
        let free=app.buttons["Shadow Island · Free"]
        XCTAssertTrue(free.waitForExistence(timeout:20))
        XCTAssertFalse(app.buttons["Travel"].isEnabled)
        app.buttons["A paid destination · 150"].tap()
        XCTAssertFalse(app.buttons["Travel"].isEnabled)
        free.tap()
        XCTAssertTrue(app.buttons["Travel"].isEnabled)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Transport confirmation";image.lifetime = .keepAlways;add(image)
        app.buttons["Travel"].tap()
        XCTAssertTrue(app.staticTexts["Boarding…"].waitForExistence(timeout:5))
        XCTAssertFalse(app.buttons["Travel"].isEnabled)
    }

    func testLongDialogueScrolling() {
        app.launchArguments=["--hud-preview","--quest-dialogue-preview","--long-dialogue-preview"]
        app.launch()
        XCTAssertTrue(app.otherElements["quest-dialogue"].waitForExistence(timeout:20))
        let top=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        top.name="Long dialogue top";top.lifetime = .keepAlways;add(top)
        let scroll=app.otherElements["quest-dialogue"].scrollViews.firstMatch
        for _ in 0..<8 { scroll.swipeUp() }
        XCTAssertTrue(app.buttons["I will help you find it."].isHittable)
        let bottom=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        bottom.name="Long dialogue bottom";bottom.lifetime = .keepAlways;add(bottom)
    }

    func testWindowCloseControls() {
        for (arguments, window, close) in [
            (["--hud-preview","--shop-preview"],"npc-shop","shop-close"),
            (["--hud-preview","--shop-preview","--shop-buy-preview"],"npc-shop","shop-close"),
            (["--hud-preview","--quest-dialogue-preview","--long-dialogue-preview"],"quest-dialogue","dialogue-close")
        ] {
            app.launchArguments=arguments;app.launch()
            XCTAssertTrue(app.otherElements[window].waitForExistence(timeout:30))
            let button=app.buttons[close]
            XCTAssertTrue(button.isHittable)
            if window == "npc-shop" {
                let panel=app.otherElements["shop-panel"]
                XCTAssertLessThan(panel.frame.height,400,"Short shop pages should fit their contents")
                let list=app.otherElements[window].scrollViews.firstMatch
                let last=list.buttons.allElementsBoundByIndex.last!
                XCTAssertLessThanOrEqual(list.frame.maxY-last.frame.maxY,8,"Do not leave a tall empty list below short shop content")
                XCTAssertGreaterThanOrEqual(panel.frame.maxY-app.buttons[arguments.contains("--shop-buy-preview") ? "Back" : "Close"].frame.maxY,18)
            }
            if arguments.contains("--shop-buy-preview") {
                let minus=app.buttons["−"],back=app.buttons["Back"]
                XCTAssertTrue(minus.exists);XCTAssertGreaterThanOrEqual(minus.frame.height,44)
                XCTAssertLessThanOrEqual(minus.frame.maxY+3,back.frame.minY,"Quantity controls must stay clear of the raised footer")
            }
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
            image.name=window+" top-right close";image.lifetime = .keepAlways;add(image)
            button.tap()
            XCTAssertFalse(app.otherElements[window].exists)
            app.terminate()
        }
    }

    func testMapCloseRetainsInspectedCamera() {
        app.launchArguments=["--hud-preview","--map-overview-preview"];app.launch()
        let map=app.buttons["hud-map"],world=app.images["game-world"]
        XCTAssertTrue(map.waitForExistence(timeout:30));map.tap()
        let grid=app.otherElements["map-grid"]
        XCTAssertTrue(grid.waitForExistence(timeout:10))
        grid.coordinate(withNormalizedOffset:CGVector(dx:0.4,dy:0.55)).press(forDuration:0.1,
            thenDragTo:grid.coordinate(withNormalizedOffset:CGVector(dx:0.6,dy:0.65)))
        expectation(for:NSPredicate(format:"value CONTAINS %@","panned"),evaluatedWith:grid)
        waitForExpectations(timeout:10)
        let focus=(grid.value as? String ?? "").components(separatedBy:"Focus ").last ?? ""
        XCTAssertFalse(focus.isEmpty);map.tap();XCTAssertFalse(grid.exists)
        expectation(for:NSPredicate(format:"value CONTAINS %@","Focus "+focus),evaluatedWith:world)
        waitForExpectations(timeout:10)
        XCTAssertTrue((world.value as? String ?? "").contains("panned"))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Map closed retaining inspected camera";image.lifetime = .keepAlways;add(image)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","centered"),evaluatedWith:world)
        waitForExpectations(timeout:10)
    }

    func testQuestStartedAndRefusalNotifications() {
        app.launchArguments=["--hud-preview","--quest-state-notification-preview"];app.launch()
        XCTAssertTrue(app.buttons["Attack"].waitForExistence(timeout:30))
        let experience=app.buttons["hud-tnl"].value as? String
        for text in ["Quest started:","Quest already started:","Quest already completed:","Quest completed:"] {
            app.buttons["Attack"].tap()
            let notice=app.staticTexts["hud-notice"]
            expectation(for:NSPredicate(format:"label BEGINSWITH %@",text),evaluatedWith:notice);waitForExpectations(timeout:6)
            XCTAssertGreaterThan(notice.label.count,text.count+2)
            XCTAssertEqual(app.buttons["hud-tnl"].value as? String,experience)
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name=text;image.lifetime = .keepAlways;add(image)
        }
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testQuestLimitNotifications() {
        app.launchArguments=["--hud-preview","--quest-limit-preview"];app.launch()
        XCTAssertTrue(app.buttons["Attack"].waitForExistence(timeout:30))
        let frame=app.images["game-world"].frame
        let experience=app.buttons["hud-tnl"].value as? String
        for text in ["more daily quests today","more weekly quests this week","any more quests today","3x / day","3x / week","selected quest is unavailable today"] {
            app.buttons["Attack"].tap();let notice=app.staticTexts["hud-notice"]
            expectation(for:NSPredicate(format:"label CONTAINS %@",text),evaluatedWith:notice);waitForExpectations(timeout:6)
            XCTAssertEqual(app.images["game-world"].frame,frame)
            XCTAssertEqual(app.buttons["hud-tnl"].value as? String,experience)
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name=notice.label;image.lifetime = .keepAlways;add(image)
        }
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testQuestNpcSpeechBalloon() {
        app.launchArguments=["--hud-preview","--quest-npc-speech-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","players 1 · NPCs 1"),evaluatedWith:world);waitForExpectations(timeout:8)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Quest NPC message expands the character name above the original sprite";shot.lifetime = .keepAlways;add(shot)
        XCTAssertTrue(app.buttons["hud-bag"].isHittable)
    }
    func testQuestCompletionNotification() {
        app.launchArguments=["--hud-preview","--quest-notification-preview"];app.launch()
        XCTAssertTrue(app.buttons["Attack"].waitForExistence(timeout:30));app.buttons["Attack"].tap()
        let notice=app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"label CONTAINS %@","Quest completed"),evaluatedWith:notice);waitForExpectations(timeout:5)
        XCTAssertTrue(notice.label.contains("25,000 EXP"));XCTAssertTrue(app.buttons["Attack"].isHittable)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Quest completion popup retains world controls and stat bars";image.lifetime = .keepAlways;add(image)
    }

    func testDialogueRequirementContext() {
        app.launchArguments=["--hud-preview","--quest-dialogue-preview","--quest-requirements-preview"];app.launch()
        XCTAssertTrue(app.otherElements["quest-dialogue"].waitForExistence(timeout:30))
        XCTAssertTrue(app.staticTexts["Preview, please bring 3 Apple. I need 3 Apple for this errand."].exists)
        XCTAssertTrue(app.buttons["Here are 3 Apple."].isHittable)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="NPC dialogue uses confirmed quest requirement names and amounts";image.lifetime = .keepAlways;add(image)
    }

    func testDialogueCharacterName() {
        app.launchArguments=["--hud-preview","--quest-dialogue-preview","--name-dialogue-preview"]
        app.launch()
        XCTAssertTrue(app.otherElements["quest-dialogue"].waitForExistence(timeout:20))
        XCTAssertTrue(app.staticTexts["Hello Preview, can you help me?"].exists)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Personalized NPC dialogue";image.lifetime = .keepAlways;add(image)
    }

    func testRestAndExperienceDropdown() {
        app.launchArguments=["--hud-preview"]
        app.launch()
        let sit=app.buttons["hud-sit"]
        XCTAssertTrue(sit.waitForExistence(timeout:10))
        sit.tap()
        expectation(for:NSPredicate(format:"value == %@","Sitting"),evaluatedWith:sit)
        waitForExpectations(timeout:5)
        let tnl=app.buttons["hud-tnl"]
        tnl.tap()
        XCTAssertTrue(app.staticTexts["hud-tnl-details"].exists)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Rest and TNL expanded";image.lifetime = .keepAlways;add(image)
        tnl.tap()
        XCTAssertFalse(app.staticTexts["hud-tnl-details"].exists)
        sit.tap()
        expectation(for:NSPredicate(format:"value == %@","Standing"),evaluatedWith:sit)
        waitForExpectations(timeout:5)
    }

    func testSkyFoxTileAnchorWithPackedGraphics() {
        app.launchArguments=["--hud-preview","--npc-anchor-preview","--sky-fox-anchor-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-map"].waitForExistence(timeout:30))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Sky Fox beside player with original placement metadata";shot.lifetime = .keepAlways;add(shot)
        app.buttons["hud-map"].tap()
        let grid=XCTAttachment(screenshot:XCUIScreen.main.screenshot());grid.name="Sky Fox and player logical tile centers";grid.lifetime = .keepAlways;add(grid)
    }
    func testNpcTileAnchorsWithPackedGraphics() {
        app.launchArguments=["--hud-preview","--npc-anchor-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-map"].waitForExistence(timeout:30))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Packed graphics rat pirate and player at tile centers";shot.lifetime = .keepAlways;add(shot)
        app.buttons["hud-map"].tap()
        let map=XCTAttachment(screenshot:XCUIScreen.main.screenshot());map.name="Rat pirate and player ground markers";map.lifetime = .keepAlways;add(map)
    }

    func testInventorySwipeScrollDoesNotRearrangeItems() {
        app.launchArguments=["--hud-preview","--inventory-layout-preview","--inventory-scroll-preview"];app.launch()
        let grid=app.scrollViews["inventory-grid"],first=app.buttons["inventory-item-0"]
        XCTAssertTrue(first.waitForExistence(timeout:30))
        let before=first.frame,slot=first.value as? String
        let finger=first.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5))
        finger.press(forDuration:0.05,thenDragTo:finger.withOffset(CGVector(dx:0,dy:-160)))
        XCTAssertLessThan(first.frame.minY,before.minY-30)
        XCTAssertEqual(first.value as? String,slot)
        XCTAssertFalse(app.images["inventory-drag-icon"].exists)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Swipe scroll retains inventory item arrangement";shot.lifetime = .keepAlways;add(shot)
        for _ in 0..<3 { if first.isHittable { break }; grid.swipeDown(velocity:.fast) }
        XCTAssertEqual(first.value as? String,slot)
        XCTAssertTrue(first.isHittable)
    }

    func testInventoryThreeLocalTabs() {
        app.launchArguments=["--hud-preview","--inventory-layout-preview"];app.launch()
        let first=app.buttons["inventory-item-0"],second=app.buttons["inventory-item-1"],large=app.buttons["inventory-item-2"]
        let one=app.buttons["inventory-tab-1"],two=app.buttons["inventory-tab-2"],three=app.buttons["inventory-tab-3"]
        XCTAssertTrue(first.waitForExistence(timeout:30));XCTAssertEqual(one.value as? String,"Selected")
        XCTAssertGreaterThanOrEqual(two.frame.height,44)
        first.press(forDuration:0.5,thenDragTo:two)
        expectation(for:NSPredicate(format:"value == %@","Selected"),evaluatedWith:two);waitForExpectations(timeout:5)
        XCTAssertTrue(first.isHittable);XCTAssertTrue(first.label.contains("quantity 3"));XCTAssertFalse(second.exists)
        let moved=XCTAttachment(screenshot:XCUIScreen.main.screenshot());moved.name="Inventory tab two after local drag";moved.lifetime = .keepAlways;add(moved)
        three.tap();XCTAssertFalse(first.exists);XCTAssertFalse(second.exists)
        XCTAssertTrue(app.staticTexts["Tab 3 is empty."].exists)
        one.tap();XCTAssertFalse(first.exists);XCTAssertTrue(second.isHittable);XCTAssertTrue(large.isHittable)
        let footprint=large.frame.size
        large.press(forDuration:0.5,thenDragTo:three)
        expectation(for:NSPredicate(format:"value == %@","Selected"),evaluatedWith:three);waitForExpectations(timeout:5)
        XCTAssertEqual(large.frame.size,footprint);XCTAssertFalse(second.exists)
        let multi=XCTAttachment(screenshot:XCUIScreen.main.screenshot());multi.name="Inventory tab three retains multi-cell artwork";multi.lifetime = .keepAlways;add(multi)
        two.tap();app.buttons["Attack"].tap()
        XCTAssertTrue(first.label.contains("quantity 4"));XCTAssertEqual(two.value as? String,"Selected")
        app.buttons["hud-bag"].tap();app.buttons["hud-bag"].tap()
        XCTAssertTrue(first.isHittable);XCTAssertEqual(two.value as? String,"Selected")
        first.press(forDuration:0.5,thenDragTo:one)
        expectation(for:NSPredicate(format:"value == %@","Selected"),evaluatedWith:one);waitForExpectations(timeout:5)
        XCTAssertTrue(first.isHittable);XCTAssertTrue(second.isHittable);XCTAssertTrue(second.label.contains("quantity 8"));XCTAssertFalse(large.exists)
    }

    func testInventoryItemRearrangement() {
        app.launchArguments=["--hud-preview","--inventory-layout-preview"];app.launch()
        let grid=app.scrollViews["inventory-grid"],first=app.buttons["inventory-item-0"],second=app.buttons["inventory-item-1"]
        XCTAssertTrue(first.waitForExistence(timeout:30));XCTAssertEqual(first.value as? String,"Column 1, row 1")
        let cell=grid.frame.width / CGFloat(max(2,min(12,Int(grid.frame.width/44))))
        let original=first.frame
        let source=first.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5))
        source.press(forDuration:0.8,thenDragTo:source.withOffset(CGVector(dx:4*cell,dy:cell)))
        let movedExpectation=XCTNSPredicateExpectation(predicate:NSPredicate(format:"value == %@","Column 5, row 2"),object:first)
        XCTAssertEqual(XCTWaiter.wait(for:[movedExpectation],timeout:5),.completed,grid.value as? String ?? "no drag state")
        XCTAssertEqual(first.value as? String,"Column 5, row 2",grid.value as? String ?? "no drag state");XCTAssertTrue(first.label.contains("quantity 3"))
        XCTAssertEqual(second.value as? String,"Column 2, row 1");XCTAssertTrue(second.label.contains("quantity 7"))
        let moved=XCTAttachment(screenshot:XCUIScreen.main.screenshot());moved.name="Local inventory arrangement with original item footprints";moved.lifetime = .keepAlways;add(moved)
        first.press(forDuration:0.8,thenDragTo:second)
        expectation(for:NSPredicate(format:"value == %@","Column 2, row 1"),evaluatedWith:first)
        waitForExpectations(timeout:5)
        XCTAssertEqual(first.value as? String,"Column 2, row 1");XCTAssertEqual(second.value as? String,"Column 5, row 2")
        let position=first.frame
        first.press(forDuration:0.8,thenDragTo:app.images["game-world"])
        XCTAssertEqual(first.frame,position);XCTAssertTrue(first.label.contains("quantity 3"))
        app.buttons["Attack"].tap()
        XCTAssertTrue(first.label.contains("quantity 4"));XCTAssertTrue(second.label.contains("quantity 8"))
        XCTAssertEqual(first.value as? String,"Column 2, row 1");XCTAssertEqual(second.value as? String,"Column 5, row 2")
        app.buttons["hud-bag"].tap();app.buttons["hud-bag"].tap()
        XCTAssertEqual(first.value as? String,"Column 2, row 1");XCTAssertNotEqual(first.frame,original)
        let retained=XCTAttachment(screenshot:XCUIScreen.main.screenshot());retained.name="Arrangement retained after authoritative quantity refresh and drawer reopen";retained.lifetime = .keepAlways;add(retained)
    }

    func testCursedEquipmentFeedback() {
        app.launchArguments=["--hud-preview","--equipment-preview","--cursed-equipment-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-paperdoll"].waitForExistence(timeout:30));app.buttons["hud-paperdoll"].tap()
        let hat=app.images.matching(NSPredicate(format:"label CONTAINS %@","Frog Head · Cursed")).firstMatch
        XCTAssertTrue(hat.waitForExistence(timeout:10));hat.doubleTap()
        XCTAssertTrue(app.staticTexts["Cursed equipment cannot be removed normally."].waitForExistence(timeout:5))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Cursed equipment refusal with unchanged paperdoll";image.lifetime = .keepAlways;add(image)
        app.buttons["hud-bag"].tap();app.buttons["inventory-item-1"].tap()
        XCTAssertTrue(app.staticTexts.matching(NSPredicate(format:"label BEGINSWITH %@","Cursed · Frog Head")).firstMatch.waitForExistence(timeout:5))
        let bag=XCTAttachment(screenshot:XCUIScreen.main.screenshot());bag.name="Cursed inventory selection detail";bag.lifetime = .keepAlways;add(bag)
    }

    func testEquipmentDoubleTapAndDrag() {
        app.launchArguments=["--hud-preview","--equipment-preview"]
        app.launch()
        let ring=app.buttons["inventory-item-0"]
        XCTAssertTrue(ring.waitForExistence(timeout:20))
        ring.doubleTap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","quantity 1"),evaluatedWith:ring)
        waitForExpectations(timeout:5)
        app.buttons["hud-paperdoll"].tap()
        let weapon=app.images["paperdoll-slot-Weapon"]
        XCTAssertTrue(weapon.waitForExistence(timeout:5))
        XCTAssertTrue(weapon.label.contains("Old Choppy"))
        XCTAssertFalse(app.images["paperdoll-slot-Ring2"].label.contains("Empty"))
        let originalFrame=weapon.frame
        let paperdoll=app.otherElements["paperdoll-equipment"]
        XCTAssertTrue(paperdoll.exists)
        XCTAssertFalse(app.scrollViews["paperdoll-equipment"].exists)
        // Dragging an empty area cannot scroll the equipment board in either axis.
        let blank=paperdoll.coordinate(withNormalizedOffset:CGVector(dx:0.6,dy:0.35))
        blank.press(forDuration:0.1,thenDragTo:blank.withOffset(CGVector(dx:-60,dy:-60)))
        XCTAssertEqual(weapon.frame,originalFrame)
        let paired=XCTAttachment(screenshot:XCUIScreen.main.screenshot());paired.name="Paired ring slots";paired.lifetime = .keepAlways;add(paired)
        weapon.doubleTap()
        expectation(for:NSPredicate(format:"label CONTAINS %@","Empty"),evaluatedWith:weapon)
        waitForExpectations(timeout:5)
        app.buttons["hud-bag"].tap()
        let returned=app.buttons.matching(NSPredicate(format:"label BEGINSWITH %@","Old Choppy,")).firstMatch
        XCTAssertTrue(returned.waitForExistence(timeout:5))
        returned.doubleTap()
        XCTAssertTrue(returned.waitForNonExistence(timeout:5))
        app.buttons["hud-paperdoll"].tap()
        XCTAssertTrue(weapon.label.contains("Old Choppy"))
        // A cancelled drag inside the Paperdoll leaves equipment intact.
        let start=weapon.coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5))
        start.press(forDuration:0.4,thenDragTo:paperdoll.coordinate(withNormalizedOffset:CGVector(dx:0.43,dy:0.45)),withVelocity:.slow,thenHoldForDuration:2)
        XCTAssertTrue(weapon.label.contains("Old Choppy"))
        XCTAssertEqual(weapon.frame,originalFrame)
        let scale=min(paperdoll.frame.width/380,(paperdoll.frame.height-44)/290)
        let gutter=paperdoll.coordinate(withNormalizedOffset:CGVector(dx:0,dy:0)).withOffset(CGVector(dx:(paperdoll.frame.width-380*scale)/2+24*scale,dy:90*scale))
        gutter.press(forDuration:0.1,thenDragTo:app.buttons["hud-bag"].coordinate(withNormalizedOffset:CGVector(dx:0.5,dy:0.5)))
        expectation(for:NSPredicate(format:"label CONTAINS %@","Empty"),evaluatedWith:weapon)
        waitForExpectations(timeout:5)
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Confirmed unequip";result.lifetime = .keepAlways;add(result)
        app.buttons["hud-bag"].tap()
        XCTAssertTrue(returned.exists)
    }

    func testRemotePaperdollItemsAreReadOnly() {
        app.launchArguments=["--hud-preview","--remote-paperdoll-preview"]
        app.launch()
        let weapon=app.images["paperdoll-slot-Weapon"]
        XCTAssertTrue(weapon.waitForExistence(timeout:20))
        let label=weapon.label
        XCTAssertTrue(label.contains("Old Choppy"))
        weapon.tap();weapon.doubleTap()
        weapon.press(forDuration:0.4,thenDragTo:app.buttons["hud-bag"])
        XCTAssertEqual(weapon.label,label)
        let details=app.staticTexts["paperdoll-item-details"]
        XCTAssertTrue(details.label.contains("Old Choppy"))
        XCTAssertTrue(details.label.contains("Damage"))
        let result=XCTAttachment(screenshot:XCUIScreen.main.screenshot());result.name="Read-only remote Paperdoll";result.lifetime = .keepAlways;add(result)
    }

    func testCraftRecipeConfirmation() {
        app.launchArguments=["--hud-preview","--craft-preview"]
        app.launch()
        let craftMenu=app.buttons["Craft items\n1 recipes"]
        XCTAssertTrue(craftMenu.waitForExistence(timeout:20));craftMenu.tap()
        let recipe=app.buttons.matching(NSPredicate(format:"label BEGINSWITH %@","Data Link\n")).firstMatch
        XCTAssertTrue(recipe.waitForExistence(timeout:5));recipe.tap()
        XCTAssertTrue(app.buttons["Craft"].isEnabled)
        let ready=XCTAttachment(screenshot:XCUIScreen.main.screenshot());ready.name="Craft recipe confirmation";ready.lifetime = .keepAlways;add(ready)
        app.terminate();app.launchArguments=["--hud-preview","--craft-preview","--craft-missing-preview"];app.launch()
        XCTAssertTrue(craftMenu.waitForExistence(timeout:20));craftMenu.tap();recipe.tap()
        XCTAssertFalse(app.buttons["Craft"].isEnabled)
        XCTAssertTrue(app.staticTexts["Missing ingredients or Eon."].exists)
        let missing=XCTAttachment(screenshot:XCUIScreen.main.screenshot());missing.name="Missing craft ingredient";missing.lifetime = .keepAlways;add(missing)
    }

    func testQuestRewardsAndAbandonConfirmation() {
        app.launchArguments=["--hud-preview","--quest-journal-preview"]
        app.launch()
        let journal=app.scrollViews["quest-journal"]
        XCTAssertTrue(journal.waitForExistence(timeout:20))
        let worldFrame=app.images["game-world"].frame
        XCTAssertTrue(app.staticTexts["quest-rewards-85"].label.contains("25,000 EXP"))
        let rewards=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        rewards.name="Quest reward preview";rewards.lifetime = .keepAlways;add(rewards)
        app.buttons["quest-abandon-85"].tap()
        let keep=app.buttons["quest-keep-85"]
        XCTAssertTrue(keep.exists)
        keep.tap()
        XCTAssertTrue(app.staticTexts["quest-name-85"].exists)
        journal.swipeDown()
        app.buttons["quest-abandon-85"].tap()
        let confirm=app.buttons["quest-confirm-abandon-85"]
        XCTAssertTrue(confirm.isHittable)
        let confirmation=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        confirmation.name="Named quest abandonment confirmation";confirmation.lifetime = .keepAlways;add(confirmation)
        confirm.tap()
        XCTAssertTrue(app.staticTexts["quest-name-85"].exists)
        XCTAssertTrue(app.staticTexts["quest-name-85"].waitForNonExistence(timeout:5))
        XCTAssertTrue(app.staticTexts["quest-name-46"].exists)
        XCTAssertEqual(app.images["game-world"].frame,worldFrame)
    }

    func testWorldPresentationFeedback() {
        app.launchArguments=["--presentation-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        for stage in 0...7 {
            expectation(for:NSPredicate(format:"value BEGINSWITH %@","Presentation stage \(stage);"),evaluatedWith:world)
            waitForExpectations(timeout:30)
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="World feedback stage \(stage)";image.lifetime = .keepAlways;add(image)
            XCTAssertTrue(app.buttons["hud-bag"].isHittable)
            XCTAssertTrue(app.buttons["Leave world"].isHittable)
            if stage<7 {app.buttons["Leave world"].tap()}
        }
        expectation(for:NSPredicate(format:"value ENDSWITH %@","sounds 7"),evaluatedWith:world);waitForExpectations(timeout:15)
    }

    func testSteppingStoneHopPresentation() {
        for (phase,height) in [("start",0),("apex",16),("land",0)] {
            app.launchArguments=["--hopping-preview","--hop-"+phase];app.launch()
            let world=app.images["game-world"]
            XCTAssertTrue(world.waitForExistence(timeout:30))
            expectation(for:NSPredicate(format:"value ENDSWITH %@","height \(height)"),evaluatedWith:world);waitForExpectations(timeout:30)
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Stepping stone hop "+phase;image.lifetime = .keepAlways;add(image)
            let frame=world.frame
            if phase == "apex" {
                app.buttons["hud-map"].tap()
                let map=XCTAttachment(screenshot:XCUIScreen.main.screenshot());map.name="Stepping stone hop apex with map";map.lifetime = .keepAlways;add(map)
                XCTAssertEqual(world.frame,frame)
            }
            XCTAssertTrue(app.buttons["Move southeast"].isHittable)
            XCTAssertTrue(app.buttons["hud-bag"].isHittable)
            app.terminate()
        }
    }

    func testPredictiveDashBeforeReply() {
        app.launchArguments=["--predictive-dash-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value CONTAINS %@","Awaiting reply; server 22,6; visual 24,6"),evaluatedWith:world);waitForExpectations(timeout:10)
        let predicted=XCTAttachment(screenshot:XCUIScreen.main.screenshot());predicted.name="Dash endpoint visible while server reply is withheld";predicted.lifetime = .keepAlways;add(predicted)
        app.buttons["Attack"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","Confirmed; original Dash clock retained"),evaluatedWith:world);waitForExpectations(timeout:10)
        let confirmed=XCTAttachment(screenshot:XCUIScreen.main.screenshot());confirmed.name="Dash confirmation keeps the same body position";confirmed.lifetime = .keepAlways;add(confirmed)
    }

    func testDashInputRetainsHeldDirection() {
        app.launchArguments=["--walking-cadence-preview","--verify-held-dash"];app.launch()
        let quick=app.buttons["hud-quick-cast"]
        XCTAssertTrue(quick.waitForExistence(timeout:30))
        XCTAssertEqual(quick.value as? String,"Held Dash input passed")
        XCTAssertEqual(app.buttons["hud-quick-cast-2"].value as? String,"Held Dash input passed")
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Dash accepts input while direction remains held";shot.lifetime = .keepAlways;add(shot)
    }

    private func walkingStepCount(_ world: XCUIElement) -> Int {
        let field=(world.value as? String ?? "").components(separatedBy:";").map{$0.trimmingCharacters(in:.whitespaces)}.first{$0.hasPrefix("steps ")}
        return Int(field?.replacingOccurrences(of:"steps ",with:"") ?? "0") ?? 0
    }

    func testWalkingAtMinimumZoomWithoutHaze() {
        app.launchArguments=["--walking-cadence-preview","--zoom-atlantis"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        expectation(for:NSPredicate(format:"value BEGINSWITH %@","Frames "),evaluatedWith:world);waitForExpectations(timeout:30)
        world.pinch(withScale:0.1,velocity:-3)
        expectation(for:NSPredicate(format:"value CONTAINS %@","zoom 0.25"),evaluatedWith:world);waitForExpectations(timeout:20)
        XCTAssertTrue((world.value as? String ?? "").contains("raster 640x"))
        XCTAssertTrue(app.staticTexts["world-distance-notice"].exists)
        let move=app.buttons["Move southeast"];move.press(forDuration:1.2);Thread.sleep(forTimeInterval:0.6)
        func frameCount()->Int {
            Int((world.value as? String ?? "").components(separatedBy:";")[0].replacingOccurrences(of:"Frames ",with:"")) ?? 0
        }
        let renderedBefore=frameCount()
        let before=walkingStepCount(world)
        move.press(forDuration:2.2)
        XCTAssertGreaterThanOrEqual(frameCount()-renderedBefore,20,"Rendering must continue while walking at minimum zoom")
        let after=walkingStepCount(world)
        XCTAssertGreaterThanOrEqual(after-before,4);XCTAssertLessThanOrEqual(after-before,9)
        Thread.sleep(forTimeInterval:0.6)
        XCTAssertEqual(walkingStepCount(world),after)
        let metrics=XCTAttachment(string:world.value as? String ?? "");metrics.name="Minimum zoom rendering and walking counters";metrics.lifetime = .keepAlways;add(metrics)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Atlantis minimum zoom without haze and bounded pixel work";shot.lifetime = .keepAlways;add(shot)
    }

    func testWalkingDisplayPacing() {
        checkWalkingDisplayPacing([(false,30),(false,500)])
    }

    private func checkWalkingDisplayPacing(_ scenarios: [(Bool,Int)]) {
        for (highRate,replyMs) in scenarios {
            app.launchArguments=["--walking-cadence-preview","--zoom-atlantis","--compare-frame-rate","--walking-reply-ms",String(replyMs)]
            if highRate {app.launchArguments.append("--high-rate-preview")}
            app.launch()
            let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
            expectation(for:NSPredicate(format:"value BEGINSWITH %@","Frames "),evaluatedWith:world);waitForExpectations(timeout:30)
            let move=app.buttons["Move southeast"]
            move.press(forDuration:1.2);Thread.sleep(forTimeInterval:0.6)
            move.press(forDuration:8)
            let metrics=XCTAttachment(string:world.value as? String ?? "")
            metrics.name="\(highRate ? 60 : 30) fps offline held movement metrics - \(replyMs)ms replies"
            metrics.lifetime = .keepAlways;add(metrics)
            XCTAssertTrue((world.value as? String ?? "").contains("boundary 0; reply-window 0; input-sample 0; stale 0"),"Steady held walking must not repeat positions: \(world.value ?? "")")
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
            shot.name="\(highRate ? 60 : 30) fps offline walking - \(replyMs)ms replies";shot.lifetime = .keepAlways;add(shot)
            app.terminate()
        }
    }

    // Primary movement regression uses the real state/decoder/writer and a
    // serialized server service interval. FramePreview tests isolate UI only.
    func testSessionMovementAndDash() {
        for replyMs in [100,550] {
            app.launchArguments=["--session-motion-preview","--motion-reply-ms",String(replyMs),"--motion-service-ms","360"]
            app.launch()
            let world=app.images["game-world"]
            XCTAssertTrue(world.waitForExistence(timeout:30))
            expectation(for:NSPredicate(format:"value BEGINSWITH %@","Session motion complete:"),evaluatedWith:world)
            waitForExpectations(timeout:45)
            let report=world.value as? String ?? ""
            XCTAssertTrue(report.contains("2 dashes"),report)
            let prefix=report.replacingOccurrences(of:"Session motion complete: ",with:"")
            let walks=Int(prefix.components(separatedBy:" ").first ?? "0") ?? 0
            XCTAssertGreaterThanOrEqual(walks,55,"Sustained real-session walking must progress: \(report)")
            let metrics=XCTAttachment(string:report);metrics.name="Real-session held walking and Dash - \(replyMs)ms replies";metrics.lifetime = .keepAlways;add(metrics)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Real-session movement endpoint - \(replyMs)ms replies";shot.lifetime = .keepAlways;add(shot)
            app.terminate()
        }
    }

    func testGhostingNoticeUsesDesktopText() {
        app.launchArguments = ["--hud-preview", "--ghosting-notice-preview"]
        app.launch()
        XCTAssertTrue(app.images["game-world"].waitForExistence(timeout: 20))
        app.buttons["Move southeast"].press(forDuration: 0.8)
        let notice = app.staticTexts["hud-notice"]
        XCTAssertTrue(notice.waitForExistence(timeout: 5))
        XCTAssertEqual(notice.label, "Keep moving into the player to pass through.")
        XCTAssertTrue(app.buttons["Move southeast"].exists)
        let capture = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        capture.name = "Original ghosting notice in existing HUD"
        capture.lifetime = .keepAlways
        add(capture)
    }

    func testDpadShortReverseTurnsWithoutWalking() {
        app.launchArguments = ["--hud-preview","--stats-preview"]
        app.launch()
        XCTAssertTrue(app.images["game-world"].waitForExistence(timeout:20))
        app.buttons["Move southeast"].press(forDuration:0.8)
        for name in ["Move northwest","Move southeast","Move northwest"] {
            let button=app.buttons[name]
            let before=button.value as? String
            button.press(forDuration:0.12)
            XCTAssertEqual(button.value as? String,before,"A short reverse tap must only turn")
        }
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Reverse taps turn without extra steps";image.lifetime = .keepAlways;add(image)
    }

    func testDpadPhysicalHoldAndRelease() {
        app.launchArguments = ["--hud-preview","--stats-preview"]
        app.launch()
        let world = app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout: 20))
        for name in ["Move southeast", "Move southwest", "Move northwest", "Move northeast"] {
            let button = app.buttons[name]
            button.press(forDuration: 1.2)
            let stopped = button.value as? String
            XCTAssertNotNil(stopped)
            XCTAssertTrue((app.buttons["hud-stats"].value as? String ?? "").contains("3 unspent stat points"))
            let released = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
            released.name = name + " immediately after physical release"
            released.lifetime = .keepAlways
            add(released)
            Thread.sleep(forTimeInterval: 1.0)
            XCTAssertEqual(button.value as? String, stopped, "Movement repeated after physical touch release")
            let settled = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
            settled.name = name + " one second after release"
            settled.lifetime = .keepAlways
            add(settled)
        }
    }

    func testLoginInput() {
        app.launchArguments = ["--keyboard-preview"]
        app.launch()
        let username = app.textFields.firstMatch
        XCTAssertTrue(username.waitForExistence(timeout: 20))
        username.tap()
        username.typeText("synthetic")
        let password = app.secureTextFields.firstMatch
        XCTAssertTrue(password.exists)
        password.tap()
        password.typeText("test-only")
        XCTAssertTrue(password.isHittable)
        XCTAssertEqual((password.value as? String ?? "").count, 9)
        XCTAssertTrue(app.buttons["remember-account"].exists)
        XCTAssertTrue(app.buttons["Sign in"].exists)
        XCTAssertFalse(app.buttons["check-server"].exists)
        XCTAssertFalse(app.buttons["forget-account"].exists)
        let screenshot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        screenshot.name = "Login keyboard and synthetic input"
        screenshot.lifetime = .keepAlways
        add(screenshot)
        // Never submit synthetic credentials or change real remembered-account settings.
    }

    func testPanelCloseAndRetainedInventoryPosition() {
        app.launchArguments=["--hud-preview","--inventory-layout-preview","--inventory-scroll-preview"];app.launch()
        let first=app.buttons["inventory-item-0"]
        XCTAssertTrue(first.waitForExistence(timeout:30));first.tap()
        let selection=app.staticTexts["inventory-selection"].label
        app.scrollViews["inventory-grid"].swipeUp()
        let y=first.frame.minY
        let close=app.buttons["hud-panel-close"]
        XCTAssertGreaterThanOrEqual(close.frame.width,44);XCTAssertGreaterThanOrEqual(close.frame.height,44)
        close.tap();XCTAssertFalse(close.exists)
        app.buttons["hud-bag"].tap()
        XCTAssertEqual(first.frame.minY,y,accuracy:2)
        XCTAssertEqual(app.staticTexts["inventory-selection"].label,selection)
        app.buttons["Attack"].tap()
        XCTAssertTrue(app.staticTexts["inventory-selection"].label.contains("×4"))
        XCTAssertEqual(first.frame.minY,y,accuracy:2)
        for tab in ["hud-stats","hud-quests","hud-skills"] {
            app.buttons[tab].tap();XCTAssertTrue(close.isHittable)
            let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Consistent close " + tab;shot.lifetime = .keepAlways;add(shot)
            close.tap();XCTAssertFalse(close.exists)
        }
        app.buttons["hud-bag"].tap()
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Retained inventory selection and position";shot.lifetime = .keepAlways;add(shot)
    }

    func testSkillsRetainScrollOnClose() {
        app.launchArguments=["--hud-preview","--skills-preview"];app.launch()
        let name=app.staticTexts["skill-name-1"];XCTAssertTrue(name.waitForExistence(timeout:30))
        app.otherElements["skills-panel"].swipeUp()
        let y=name.frame.minY
        app.buttons["hud-panel-close"].tap();app.buttons["hud-skills"].tap()
        XCTAssertEqual(name.frame.minY,y,accuracy:2)
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Retained skill list position";shot.lifetime = .keepAlways;add(shot)
    }

    func testInventorySelectionAndStableViewport() {
        app.launchArguments = ["--hud-preview", "--expanded"]
        app.launch()
        let item = app.buttons["inventory-item-0"]
        XCTAssertTrue(item.waitForExistence(timeout: 20))
        let world = app.images["game-world"]
        let worldFrame = world.frame
        let attackFrame = app.buttons["Attack"].frame
        item.tap()
        XCTAssertNotEqual(app.staticTexts["inventory-selection"].label, "Select an item")
        app.scrollViews["inventory-grid"].swipeUp()
        XCTAssertEqual(world.frame, worldFrame)
        XCTAssertEqual(app.buttons["Attack"].frame, attackFrame)
        let screenshot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        screenshot.name = "Inventory original item footprints"
        screenshot.lifetime = .keepAlways
        add(screenshot)
        XCTAssertEqual(app.buttons["hud-bag"].value as? String,"Open")
        app.buttons["hud-bag"].tap()
        XCTAssertEqual(app.buttons["hud-bag"].value as? String,"Closed")
        XCTAssertEqual(world.frame, worldFrame)
        XCTAssertEqual(app.buttons["Attack"].frame, attackFrame)
        app.buttons["hud-stats"].tap()
        XCTAssertEqual(app.staticTexts["stat-hp"].label,"HP: 100 / 100")
        XCTAssertEqual(app.staticTexts["stat-stamina"].label,"Stamina: 60 / 100")
        let stats = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        stats.name = "Server-derived stats and unknown fields"
        stats.lifetime = .keepAlways
        add(stats)
        app.buttons["hud-chat"].tap()
        XCTAssertEqual(app.buttons["hud-chat"].value as? String,"Open")
        XCTAssertEqual(app.buttons["hud-stats"].value as? String,"Closed")
        app.buttons["hud-chat"].tap()
        XCTAssertEqual(app.buttons["hud-chat"].value as? String,"Closed")
        app.buttons["hud-paperdoll"].tap()
        XCTAssertTrue(app.otherElements["paperdoll-equipment"].exists)
        XCTAssertEqual(app.buttons["hud-paperdoll"].value as? String,"Open")
        XCTAssertEqual(app.buttons["hud-chat"].value as? String,"Closed")
        let doll = XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        doll.name="Paperdoll and selected control"
        doll.lifetime = .keepAlways
        add(doll)
        XCTAssertEqual(world.frame, worldFrame)
        XCTAssertEqual(app.buttons["Attack"].frame, attackFrame)
    }

    func testProgressAboveCredentials() {
        app.launchArguments=["--login-preview","--status-preview"]
        app.launch()
        let field=app.textFields.firstMatch
        XCTAssertTrue(field.waitForExistence(timeout:20))
        XCTAssertLessThanOrEqual(app.staticTexts["server-status"].frame.maxY,field.frame.minY)
        XCTAssertGreaterThan(app.images["login-splash"].frame.maxY,app.frame.maxY-8)
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        image.name="Login progress above form and bottom artwork overlap";image.lifetime = .keepAlways;add(image)
    }

    func testLoginServerNotice() {
        for closed in [false,true] {
            app.launchArguments=["--login-preview","--login-notice-preview"]
            if closed { app.launchArguments.append("--login-closed-preview") }
            app.launch()
            let field=app.textFields.firstMatch
            XCTAssertTrue(field.waitForExistence(timeout:20))
            let detail=app.staticTexts.matching(NSPredicate(format:"label CONTAINS %@","Please wait before trying again.")).firstMatch
            XCTAssertTrue(detail.exists)
            XCTAssertLessThanOrEqual(detail.frame.maxY,field.frame.minY)
            XCTAssertFalse(app.buttons["leave-selection"].exists)
            XCTAssertFalse(app.staticTexts["Sign-in accepted"].exists)
            let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
            image.name=closed ? "Server notice after connection closes" : "Server notice while sign-in remains unconfirmed"
            image.lifetime = .keepAlways
            add(image)
            app.terminate()
        }
    }

    func testZoomAndReorganizedControls() {
        app.launchArguments=["--hud-preview"]
        app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:20))
        let navigation=["hud-bag","hud-quests","hud-stats","hud-chat","hud-skills"].map { app.buttons[$0] }
        for index in 1..<navigation.count {
            XCTAssertTrue(navigation[index].isHittable)
            XCTAssertLessThan(navigation[index-1].frame.maxX,navigation[index].frame.minX)
        }
        let attack=app.buttons["Attack"]
        let attackFrame=attack.frame
        let worldFrame=world.frame
        world.pinch(withScale:2,velocity:1)
        XCTAssertTrue((world.value as? String ?? "").contains("Zoom"))
        XCTAssertEqual(world.frame,worldFrame)
        XCTAssertEqual(attack.frame,attackFrame)
        let zoom=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        zoom.name="Pinch zoom and three-column controls";zoom.lifetime = .keepAlways;add(zoom)
        world.pinch(withScale:0.25,velocity:-1)
        let zoomValue=Double((world.value as? String ?? "").split(separator:" ").dropFirst().first?.replacingOccurrences(of:"×",with:"") ?? "")
        XCTAssertNotNil(zoomValue)
        XCTAssertLessThan(zoomValue ?? 1,1)
        XCTAssertGreaterThanOrEqual(zoomValue ?? 0,0.25)
        XCTAssertEqual(world.frame,worldFrame)
        XCTAssertEqual(attack.frame,attackFrame)
        let overview=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        overview.name="Zoomed-out map overview";overview.lifetime = .keepAlways;add(overview)
        let start=world.coordinate(withNormalizedOffset:CGVector(dx:0.35,dy:0.5))
        let end=world.coordinate(withNormalizedOffset:CGVector(dx:0.65,dy:0.5))
        start.press(forDuration:0.1,thenDragTo:end)
        XCTAssertTrue((world.value as? String ?? "").contains("panned"),world.value as? String ?? "No camera state")
        attack.tap()
        XCTAssertTrue((world.value as? String ?? "").contains("centered"))
        XCTAssertTrue((world.value as? String ?? "").contains(String(format:"Zoom %.2f×",zoomValue ?? 0)))
        app.buttons["hud-quests"].tap()
        XCTAssertEqual(app.buttons["hud-quests"].value as? String,"Open")
        app.buttons["hud-quests"].tap()
        XCTAssertEqual(app.buttons["hud-quests"].value as? String,"Closed")
        let before=attack.value as? String
        app.buttons["Move northwest"].press(forDuration:0.5)
        XCTAssertTrue(attack.isEnabled)
        XCTAssertEqual(attack.value as? String,before)
        XCTAssertFalse(app.buttons["Use"].exists)
    }

    func testMapPanAndAttackRecenter() {
        app.launchArguments=["--hud-preview"]
        app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:20))
        let frame=world.frame
        let attack=app.buttons["Attack"]
        let attackFrame=attack.frame
        let centeredPixels=world.screenshot().pngRepresentation
        let start=world.coordinate(withNormalizedOffset:CGVector(dx:0.35,dy:0.5))
        let end=world.coordinate(withNormalizedOffset:CGVector(dx:0.7,dy:0.6))
        start.press(forDuration:0.2,thenDragTo:end)
        XCTAssertTrue((world.value as? String ?? "").contains("panned"),world.value as? String ?? "No camera state")
        XCTAssertEqual(world.frame,frame)
        XCTAssertEqual(attack.frame,attackFrame)
        XCTAssertNotEqual(world.screenshot().pngRepresentation,centeredPixels)
        let panned=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        panned.name="Dragged map without moving HUD";panned.lifetime = .keepAlways;add(panned)
        let fixedCamera=world.value as? String
        app.buttons["Move northwest"].press(forDuration:0.8)
        XCTAssertEqual(world.value as? String,fixedCamera,"Walking must not move the inspected camera")
        let walked=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        walked.name="Fixed inspection camera after walking";walked.lifetime = .keepAlways;add(walked)
        app.buttons["hud-paperdoll"].tap()
        XCTAssertTrue((world.value as? String ?? "").contains("panned"),world.value as? String ?? "No camera state")
        app.buttons["hud-paperdoll"].tap()
        attack.tap()
        XCTAssertTrue((world.value as? String ?? "").contains("centered"))
        let capture=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        capture.name="Camera recentered and refreshed buttons";capture.lifetime = .keepAlways;add(capture)
    }

    func testHeldAttackStopsOnRelease() {
        app.launchArguments = ["--hud-preview"]
        app.launch()
        let attack = app.buttons["Attack"]
        XCTAssertTrue(attack.waitForExistence(timeout:20))
        attack.press(forDuration:1.6)
        let count = Int(attack.value as? String ?? "") ?? 0
        XCTAssertGreaterThanOrEqual(count, 2)
        XCTAssertLessThanOrEqual(count, 4)
        Thread.sleep(forTimeInterval:0.8)
        XCTAssertEqual(Int(attack.value as? String ?? ""),count)
    }

    func testSoftwareKeyboardLayout() throws {
        app.launchArguments = ["--keyboard-preview"]
        app.launch()
        let field=app.textFields.firstMatch
        XCTAssertTrue(field.waitForExistence(timeout:20))
        field.tap()
        let keyboard=app.keyboards.firstMatch
        expectation(for:NSPredicate { _,_ in
            keyboard.exists && keyboard.frame.intersection(self.app.frame).height>100
        },evaluatedWith:app);waitForExpectations(timeout:10)
        field.typeText("synthetic")
        XCTAssertGreaterThan(keyboard.frame.intersection(app.frame).height,100)
        let screenshot=XCTAttachment(screenshot:XCUIScreen.main.screenshot())
        screenshot.name="Software keyboard layout"
        screenshot.lifetime = .keepAlways
        add(screenshot)
        field.typeText("\n")
        let password=app.secureTextFields.firstMatch
        XCTAssertTrue(password.isHittable)
        password.typeText("test-only")
        app.coordinate(withNormalizedOffset:CGVector(dx:0.9,dy:0.16)).tap()
        expectation(for:NSPredicate { _,_ in
            !keyboard.exists || keyboard.frame.intersection(self.app.frame).height<=100
        },evaluatedWith:app)
        waitForExpectations(timeout:5)
        XCTAssertEqual(field.value as? String,"synthetic")
        XCTAssertEqual((password.value as? String ?? "").count,9)
    }

    func testAuctionOwnListingActions() {
        app.launchArguments=["--hud-preview","--auction-own-preview"];app.launch()
        let listed=app.buttons["auction-row-0"]
        XCTAssertTrue(listed.waitForExistence(timeout:30));listed.tap()
        XCTAssertTrue(app.staticTexts["auction-review-text"].label.contains("125"))
        XCTAssertTrue(app.buttons["auction-review-accept"].label.contains("Delist"))
        app.buttons["auction-review-cancel"].tap()
        app.buttons["auction-row-1"].tap()
        XCTAssertTrue(app.staticTexts["auction-review-text"].label.contains("150"))
        XCTAssertTrue(app.buttons["auction-review-accept"].label.contains("Collect"))
        app.buttons["auction-review-cancel"].tap()
        XCTAssertTrue(listed.isHittable)
    }

    func testAuctionSellingReviewAndCancellation() {
        app.launchArguments=["--hud-preview","--auction-preview","--auction-sell-preview"];app.launch()
        let row=app.buttons["auction-row-0"]
        XCTAssertTrue(row.waitForExistence(timeout:30));row.tap()
        let list=app.buttons["auction-search"]
        XCTAssertEqual(list.label,"List item");list.tap()
        let price=app.textFields["auction-sale-price"]
        XCTAssertTrue(price.isHittable)
        XCTAssertEqual(price.value as? String,"Price per lot in Eons")
        let lots=app.textFields["auction-sale-lots"]
        XCTAssertEqual(lots.value as? String,"1")
        app.buttons["auction-sale-max"].tap()
        XCTAssertEqual(lots.value as? String,"2")
        price.tap();price.typeText("9")
        let confirm=app.buttons["auction-sale-confirm"]
        XCTAssertFalse(confirm.isEnabled)
        price.typeText(XCUIKeyboardKey.delete.rawValue + "125")
        XCTAssertTrue(app.staticTexts["auction-sale-summary"].label.contains("250 Eons"))
        XCTAssertEqual(confirm.label,"List 2 lots")
        confirm.tap()
        XCTAssertTrue(app.staticTexts["auction-status"].label.contains("2 lots at 125 Eons per lot"))
        list.tap()
        XCTAssertEqual(lots.value as? String,"1")
        XCTAssertEqual(price.value as? String,"Price per lot in Eons")
        app.buttons["auction-sale-cancel"].tap()
        XCTAssertTrue(row.isHittable)
        app.buttons["auction-close"].tap()
        XCTAssertFalse(app.otherElements["auction-market"].exists)
    }

    func testAuctionReviewAndCancellation() {
        app.launchArguments=["--hud-preview","--auction-preview"];app.launch()
        let row=app.buttons["auction-row-0"]
        XCTAssertTrue(row.waitForExistence(timeout:30));row.tap()
        let review=app.staticTexts["auction-review-text"]
        XCTAssertTrue(review.label.contains("125"));XCTAssertTrue(review.label.contains("20"))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Auction explicit whole listing review";shot.lifetime = .keepAlways;add(shot)
        app.buttons["auction-review-cancel"].tap();XCTAssertTrue(row.isHittable)
        app.buttons["auction-close"].tap();XCTAssertFalse(app.otherElements["auction-market"].exists)
        app.buttons["hud-more"].tap();app.buttons["more-auction"].tap()
        XCTAssertTrue(app.textFields["auction-query"].isHittable)
        app.buttons["auction-collect"].tap()
        XCTAssertTrue(app.staticTexts["auction-status"].label.contains("unavailable"))
        let empty=XCTAttachment(screenshot:XCUIScreen.main.screenshot());empty.name="Auction collection unavailable without session";empty.lifetime = .keepAlways;add(empty)
        app.buttons["auction-close"].tap()
    }

    func testGiftReviewDismissedOnBackground() {
        app.launchArguments=["--hud-preview","--auction-preview","--gift-preview"];app.launch()
        XCTAssertTrue(app.buttons["auction-row-0"].waitForExistence(timeout:30));app.buttons["auction-row-0"].tap()
        XCTAssertTrue(app.staticTexts["auction-review-text"].label.contains("20"))
        let shot=XCTAttachment(screenshot:XCUIScreen.main.screenshot());shot.name="Gift Box collection review";shot.lifetime = .keepAlways;add(shot)
        XCUIDevice.shared.press(.home);app.activate()
        XCTAssertFalse(app.buttons["auction-review-accept"].exists)
        XCTAssertFalse(app.otherElements["auction-market"].exists)
    }

    func testMoreMenuPreservesHudAndOpensTools() {
        app.launchArguments=["--hud-preview","--lookup-preview"];app.launch()
        XCTAssertTrue(app.buttons["lookup-close"].waitForExistence(timeout:30));app.buttons["lookup-close"].tap()
        let more=app.buttons["hud-more"],map=app.buttons["hud-map"],world=app.images["game-world"]
        let viewport=world.frame,move=app.buttons["Move southeast"],attack=app.buttons["Attack"].frame
        XCTAssertTrue(more.isHittable);XCTAssertTrue(map.isHittable)
        XCTAssertLessThan(map.frame.maxX,more.frame.minX)
        for button in [more,map] {XCTAssertGreaterThanOrEqual(button.frame.width,44);XCTAssertGreaterThanOrEqual(button.frame.height,44)}
        let footer=XCTAttachment(screenshot:XCUIScreen.main.screenshot());footer.name="Preserved sword with Map left and More right";footer.lifetime = .keepAlways;add(footer)
        more.tap()
        XCTAssertTrue(app.buttons["more-item-lookup"].isHittable)
        XCTAssertTrue(app.buttons["more-auction"].isEnabled)
        XCTAssertFalse(move.isHittable,"Local menu must capture touches above gameplay controls")
        XCTAssertEqual(world.frame,viewport)
        let menu=XCTAttachment(screenshot:XCUIScreen.main.screenshot());menu.name="More tools in bounded original wood menu";menu.lifetime = .keepAlways;add(menu)
        app.buttons["more-range"].tap()
        XCTAssertTrue(app.textViews["lookup-details"].waitForExistence(timeout:5))
        XCTAssertTrue((app.textViews["lookup-details"].value as? String ?? "").contains("(23, 29)"))
        app.buttons["lookup-close"].tap()
        more.tap();app.buttons["more-item-lookup"].tap()
        let query=app.textFields["lookup-query"];query.tap();query.typeText("Dagger");app.buttons["lookup-search"].tap()
        expectation(for:NSPredicate(format:"value CONTAINS %@","Preview Workshop"),evaluatedWith:app.textViews["lookup-details"]);waitForExpectations(timeout:5)
        app.buttons["lookup-close"].tap()
        more.tap();app.buttons["more-players"].tap();XCTAssertTrue(app.buttons["players-nearby-tab"].isHittable)
        more.tap();app.buttons["hud-more-close"].tap()
        XCTAssertFalse(app.otherElements["hud-more-menu"].exists);XCTAssertEqual(world.frame,viewport);XCTAssertEqual(app.buttons["Attack"].frame,attack)
        more.tap();XCUIDevice.shared.press(.home);app.activate()
        expectation(for:NSPredicate { _,_ in more.isHittable },evaluatedWith:app);waitForExpectations(timeout:8)
        XCTAssertFalse(app.otherElements["hud-more-menu"].exists);XCTAssertTrue(more.isHittable)
        move.press(forDuration:0.7)
        XCTAssertGreaterThan(Int(move.value as? String ?? "0") ?? 0,0)
    }

    func testPrivacyAndLicensesInHud() {
        app.launchArguments=["--hud-preview"];app.launch()
        let more=app.buttons["hud-more"];XCTAssertTrue(more.waitForExistence(timeout:30));more.tap()
        let audio=app.buttons["hud-audio"];audio.tap()
        app.buttons["app-information"].tap()
        let text=app.staticTexts["server-information-text"]
        XCTAssertTrue(text.waitForExistence(timeout:5))
        XCTAssertTrue(text.label.contains("device Keychain"))
        XCTAssertTrue(text.label.contains("Permission is hereby granted"))
        XCTAssertFalse(text.label.contains("License text unavailable"))
        let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="In-app privacy facts and bundled acknowledgments";image.lifetime = .keepAlways;add(image)
        app.scrollViews["server-information-scroll"].swipeUp()
        app.buttons["server-information-close"].tap()
        XCTAssertTrue(app.buttons["audio-effects"].isHittable)
        app.buttons["Done"].tap();XCTAssertTrue(more.isHittable)
    }

    func testAudioPreferencesInHud() {
        app.launchArguments=["--hud-preview"];app.launch()
        let more=app.buttons["hud-more"],audio=app.buttons["hud-audio"]
        XCTAssertTrue(more.waitForExistence(timeout:30));more.tap();XCTAssertTrue(audio.isHittable)
        XCTAssertFalse(app.buttons["hud-players"].exists)
        let world=app.images["game-world"],frame=world.frame
        audio.tap()
        let effects=app.buttons["audio-effects"]
        XCTAssertTrue(effects.waitForExistence(timeout:5))
        if effects.value as? String != "Off" {effects.tap()}
        XCTAssertEqual(effects.value as? String,"Off")
        app.sliders["Sound effects volume"].adjust(toNormalizedSliderPosition:0.6)
        app.sliders["Music volume"].adjust(toNormalizedSliderPosition:0.4)
        if app.buttons["audio-music"].value as? String != "On" {app.buttons["audio-music"].tap()}
        let options=XCTAttachment(screenshot:XCUIScreen.main.screenshot());options.name="HUD music and effects controls";options.lifetime = .keepAlways;add(options)
        app.buttons["Done"].tap();XCTAssertFalse(effects.exists);XCTAssertEqual(world.frame,frame)
        let footer=XCTAttachment(screenshot:XCUIScreen.main.screenshot());footer.name="Map and More beside the preserved decorative sword";footer.lifetime = .keepAlways;add(footer)
        app.terminate();app.launch();XCTAssertTrue(more.waitForExistence(timeout:30));more.tap();audio.tap()
        XCTAssertEqual(effects.value as? String,"Off")
        XCTAssertEqual(app.buttons["audio-music"].value as? String,"On")
        effects.tap();app.buttons["Done"].tap()
        app.buttons["hud-chat"].tap();XCTAssertTrue(more.isHittable);more.tap();audio.tap()
        XCTAssertTrue(effects.waitForExistence(timeout:5));app.buttons["Done"].tap()
        app.terminate();app.launchArguments=["--selection-preview"];app.launch()
        XCTAssertTrue(app.buttons["Next character"].waitForExistence(timeout:30))
        XCTAssertFalse(app.buttons["selection-audio"].exists);XCTAssertFalse(app.buttons["selection-sound-effects"].exists)
        let selection=XCTAttachment(screenshot:XCUIScreen.main.screenshot());selection.name="Character selection without audio controls";selection.lifetime = .keepAlways;add(selection)
    }

    func testEmotePickerInCompactChat() {
        app.launchArguments=["--extended-presentation-preview"];app.launch()
        XCTAssertTrue(app.buttons["hud-chat"].waitForExistence(timeout:30));app.buttons["hud-chat"].tap()
        let emotes=app.buttons["chat-emotes"];XCTAssertTrue(emotes.waitForExistence(timeout:5));XCTAssertTrue(emotes.isHittable)
        let chat=XCTAttachment(screenshot:XCUIScreen.main.screenshot());chat.name="Compact chat with emote control and footer";chat.lifetime = .keepAlways;add(chat)
        emotes.tap();XCTAssertTrue(app.buttons["emote-1"].waitForExistence(timeout:5))
        let picker=XCTAttachment(screenshot:XCUIScreen.main.screenshot());picker.name="Original emote artwork picker";picker.lifetime = .keepAlways;add(picker)
        app.buttons["emote-7"].tap();XCTAssertFalse(app.buttons["emote-1"].exists)
        XCTAssertTrue(app.staticTexts["Selected emote: 7"].waitForExistence(timeout:5))
    }

    func testExtendedWorldPresentation() {
        app.launchArguments=["--extended-presentation-preview"];app.launch()
        let world=app.images["game-world"];XCTAssertTrue(world.waitForExistence(timeout:30))
        for stage in 0...12 {
            expectation(for:NSPredicate(format:"value BEGINSWITH %@","Presentation stage \(stage);"),evaluatedWith:world);waitForExpectations(timeout:15)
            if stage>=8 {
                let image=XCTAttachment(screenshot:XCUIScreen.main.screenshot());image.name="Extended presentation stage \(stage)";image.lifetime = .keepAlways;add(image)
            }
            if stage<12 {app.buttons["Leave world"].tap()}
        }
        XCTAssertFalse((world.value as? String ?? "").contains("music 0;"),"Original map MIDI should start on the simulator")
    }

    func testMapMusicWithBundledInstruments() {
        app.launchArguments=["--extended-presentation-preview"];app.launch()
        let world=app.images["game-world"]
        XCTAssertTrue(world.waitForExistence(timeout:30))
        let playing=XCTNSPredicateExpectation(predicate:NSPredicate(format:"value CONTAINS %@ AND value CONTAINS %@","advancing True","AVAudioSessionCategoryPlayback"),object:world)
        XCTAssertEqual(XCTWaiter.wait(for:[playing],timeout:15),.completed)
    }

    func testCharacterNavigation() {
        app.launchArguments = ["--selection-preview"]
        app.launch()
        let next = app.buttons["Next character"]
        XCTAssertTrue(next.waitForExistence(timeout: 20))
        XCTAssertTrue(app.staticTexts["1 / 3"].exists)
        next.tap()
        XCTAssertTrue(app.staticTexts["2 / 3"].waitForExistence(timeout: 5))
        app.buttons["Previous character"].tap()
        XCTAssertTrue(app.staticTexts["1 / 3"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["Delete"].exists)
        XCTAssertGreaterThanOrEqual(app.images["login-splash"].frame.minY, app.buttons["leave-selection"].frame.maxY)
        let screenshot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        screenshot.name = "Character navigation"
        screenshot.lifetime = .keepAlways
        add(screenshot)
    }
}
