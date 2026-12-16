// Host-only test helper. Never linked into the iPhone app.
// CoreSimulator exposes this runtime operation but simctl has no keyboard command.
// Signature cross-check: facebook/idb PrivateHeaders/CoreSimulator/SimDevice.h (MIT).
#import <Foundation/Foundation.h>
#import <dlfcn.h>

@interface NSObject (EndlessSimulatorKeyboard)
+ (id)sharedServiceContextForDeveloperDir:(NSString *)path error:(NSError **)error;
- (id)defaultDeviceSetWithError:(NSError **)error;
- (NSArray *)availableDevices;
- (NSUUID *)UDID;
- (NSUInteger)state;
- (BOOL)setHardwareKeyboardEnabled:(BOOL)enabled keyboardType:(unsigned char)type error:(NSError **)error;
@end

int main(int argc,const char **argv)
{
    @autoreleasepool {
        if(argc!=3 || ![[NSUUID alloc] initWithUUIDString:@(argv[2])]) {
            fprintf(stderr,"Expected developer directory and simulator UUID.\n");return 2;
        }
        NSString *developer=@(argv[1]);
        NSArray *paths=@[@"/Library/Developer/PrivateFrameworks/CoreSimulator.framework/CoreSimulator",
            [developer stringByAppendingPathComponent:@"Library/PrivateFrameworks/CoreSimulator.framework/CoreSimulator"]];
        void *framework=NULL;
        for(NSString *path in paths)if((framework=dlopen(path.fileSystemRepresentation,RTLD_NOW)))break;
        Class service=NSClassFromString(@"SimServiceContext");
        if(!framework || ![service respondsToSelector:@selector(sharedServiceContextForDeveloperDir:error:)]) {
            fprintf(stderr,"This Xcode does not expose the required CoreSimulator service.\n");return 1;
        }
        NSError *error=nil;
        id context=[service sharedServiceContextForDeveloperDir:developer error:&error];
        if(![context respondsToSelector:@selector(defaultDeviceSetWithError:)]) {
            fprintf(stderr,"Cannot open simulator service: %s\n",error.description.UTF8String?:"unavailable");return 1;
        }
        id set=[context defaultDeviceSetWithError:&error];
        NSUUID *wanted=[[NSUUID alloc] initWithUUIDString:@(argv[2])];
        for(id device in [set availableDevices]) {
            if(![[device UDID] isEqual:wanted])continue;
            if([device state]!=3) {fprintf(stderr,"The selected simulator must be booted.\n");return 1;}
            if(![device respondsToSelector:@selector(setHardwareKeyboardEnabled:keyboardType:error:)]) {
                fprintf(stderr,"This simulator does not expose runtime keyboard control.\n");return 1;
            }
            // Runtime HID attachment only: no defaults/plist writes or developer preference changes.
            if(![device setHardwareKeyboardEnabled:NO keyboardType:0 error:&error]) {
                fprintf(stderr,"Cannot detach simulator hardware keyboard: %s\n",error.description.UTF8String?:"unknown error");return 1;
            }
            puts("Simulator hardware keyboard detached for software-keyboard tests.");return 0;
        }
        fprintf(stderr,"Selected simulator was not found: %s\n",error.description.UTF8String?:"check its UUID");return 1;
    }
}
