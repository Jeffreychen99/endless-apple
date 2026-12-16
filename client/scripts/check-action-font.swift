import AppKit
import CoreText
let root=URL(fileURLWithPath:#filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
let url=root.appendingPathComponent("client/apps/resources/Fonts/EOHandPaintedPixel.ttf")
var error:Unmanaged<CFError>?
precondition(CTFontManagerRegisterFontsForURL(url as CFURL,.process,&error))
let font=CTFontCreateWithName("EOHandPaintedPixel-Regular" as CFString,24,nil)
precondition((CTFontCopyPostScriptName(font) as String)=="EOHandPaintedPixel-Regular")
for text in ["Login","Delete","Paperdoll","Connect","Create Character","eeeeee","Loadouts 12/34","Forgot Password","Collect all","L l ll"] {
 let attrs:[NSAttributedString.Key:Any]=[.font:font]
 let line=CTLineCreateWithAttributedString(NSAttributedString(string:text,attributes:attrs))
 var ids:[CGGlyph]=[]
 for run in CTLineGetGlyphRuns(line) as! [CTRun] {
  let attributes=CTRunGetAttributes(run) as NSDictionary
  let shapedFont=attributes[kCTFontAttributeName] as! CTFont
  precondition((CTFontCopyPostScriptName(shapedFont) as String)=="EOHandPaintedPixel-Regular","Unexpected font fallback")
  let count=CTRunGetGlyphCount(run)
  var glyphs=[CGGlyph](repeating:0,count:count)
  var positions=[CGPoint](repeating:.zero,count:count)
  CTRunGetGlyphs(run,CFRange(location:0,length:0),&glyphs)
  CTRunGetPositions(run,CFRange(location:0,length:0),&positions)
  precondition(positions.allSatisfy{$0.y==0},"Baseline must remain stable")
  precondition(glyphs.allSatisfy{$0 != 0},"Missing glyph")
  ids+=glyphs
 }
 if ["Login","Delete","Paperdoll"].contains(text) {precondition(ids.count==1,"Approved G3 word contour was not selected")}
 if text=="eeeeee" {precondition(Set(ids).count>=3,"Contextual alternates did not shape")}
 print("PASS \(text): \(ids)")
}

// Native shaping must consume the optical pair positions, including alternates.
func width(_ text:String, unkerned:Bool=false)->Double {
 var attrs:[NSAttributedString.Key:Any]=[.font:font]
 if unkerned {attrs[.kern]=0}
 let line=CTLineCreateWithAttributedString(NSAttributedString(string:text,attributes:attrs))
 return CTLineGetTypographicBounds(line,nil,nil,nil)
}
for text in ["Invite to party","Forgot Password","Trade","Equipment","Create Character"] {
 precondition(width(text)<width(text,unkerned:true),"Optical kerning missing: \(text)")
 print("PASS pair spacing \(text): \(width(text,unkerned:true)) -> \(width(text))")
}
for text in ["Login","Delete","Paperdoll","View Credits"] {
 precondition(abs(width(text)-width(text,unkerned:true))<0.01,"Approved word spacing changed: \(text)")
}
