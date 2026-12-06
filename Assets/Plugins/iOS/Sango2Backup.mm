// Save backup folder. The player picks a folder once in the Files app (iCloud Drive or On My iPhone); every
// save is copied into it, so the saves survive deleting the app (the app's own folder is removed with it).
// The permission to the folder is kept as a security-scoped bookmark in NSUserDefaults (lost with the app,
// so after a reinstall the player picks the folder again and the saves are restored from it).
// All file work runs on a background queue; the game never waits for the folder.
#import <UIKit/UIKit.h>
#import <Foundation/Foundation.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>

static NSString* const kBookmark = @"sango2.backup.bookmark";
static volatile int sPick = 0;   // 0 idle, 1 picker open, 2 folder chosen, 3 cancelled or failed

static dispatch_queue_t BackupQueue(void)
{
    static dispatch_queue_t q; static dispatch_once_t once;
    dispatch_once(&once, ^{ q = dispatch_queue_create("sango2.backup", DISPATCH_QUEUE_SERIAL); });
    return q;
}

// Opens the saved folder. status: 0 none chosen, 1 usable, 2 chosen but unreachable (deleted, iCloud signed out).
// On success the caller must call stopAccessingSecurityScopedResource.
static NSURL* OpenFolder(int* status)
{
    NSData* b = [NSUserDefaults.standardUserDefaults dataForKey:kBookmark];
    if (!b) { *status = 0; return nil; }
    BOOL stale = NO; NSError* e = nil;
    NSURL* u = [NSURL URLByResolvingBookmarkData:b options:0 relativeToURL:nil bookmarkDataIsStale:&stale error:&e];
    if (!u || ![u startAccessingSecurityScopedResource]) { *status = 2; return nil; }
    BOOL isDir = NO;
    if (![NSFileManager.defaultManager fileExistsAtPath:u.path isDirectory:&isDir] || !isDir)
    {
        [u stopAccessingSecurityScopedResource]; *status = 2; return nil;
    }
    if (stale)
    {
        NSData* nb = [u bookmarkDataWithOptions:0 includingResourceValuesForKeys:nil relativeToURL:nil error:nil];
        if (nb) [NSUserDefaults.standardUserDefaults setObject:nb forKey:kBookmark];
    }
    *status = 1; return u;
}

static UIViewController* TopController(void)
{
    UIWindow* w = nil;
    for (UIScene* s in UIApplication.sharedApplication.connectedScenes)
        if ([s isKindOfClass:UIWindowScene.class])
            for (UIWindow* x in ((UIWindowScene*)s).windows) if (x.isKeyWindow) w = x;
    if (!w) w = UIApplication.sharedApplication.windows.firstObject;
    UIViewController* v = w.rootViewController;
    while (v.presentedViewController) v = v.presentedViewController;
    return v;
}

@interface Sango2PickDelegate : NSObject <UIDocumentPickerDelegate>
@end
@implementation Sango2PickDelegate
- (void)documentPicker:(UIDocumentPickerViewController*)controller didPickDocumentsAtURLs:(NSArray<NSURL*>*)urls
{
    NSURL* u = urls.firstObject; BOOL ok = NO;
    if (u && [u startAccessingSecurityScopedResource])
    {
        NSData* b = [u bookmarkDataWithOptions:0 includingResourceValuesForKeys:nil relativeToURL:nil error:nil];
        [u stopAccessingSecurityScopedResource];
        if (b) { [NSUserDefaults.standardUserDefaults setObject:b forKey:kBookmark]; [NSUserDefaults.standardUserDefaults synchronize]; ok = YES; }
    }
    sPick = ok ? 2 : 3;
}
- (void)documentPickerWasCancelled:(UIDocumentPickerViewController*)controller { sPick = 3; }
@end
static Sango2PickDelegate* sPickDelegate;

// 0 none chosen, 1 usable, 2 chosen but unreachable.
extern "C" int Sango2_BackupStatus(void)
{
    int st = 0; NSURL* u = OpenFolder(&st);
    if (u) [u stopAccessingSecurityScopedResource];
    return st;
}

// Shows the folder picker. Poll Sango2_BackupPickResult for the outcome.
extern "C" void Sango2_BackupPick(void)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        sPick = 1;
        sPickDelegate = [Sango2PickDelegate new];
        UIDocumentPickerViewController* p = [[UIDocumentPickerViewController alloc] initForOpeningContentTypes:@[UTTypeFolder]];
        p.delegate = sPickDelegate; p.allowsMultipleSelection = NO;
        UIViewController* top = TopController();
        if (!top) { sPick = 3; return; }
        [top presentViewController:p animated:YES completion:nil];
    });
}

// 0 idle, 1 picker open, 2 folder chosen, 3 cancelled/failed. 2 and 3 are reported once.
extern "C" int Sango2_BackupPickResult(void)
{
    int r = sPick; if (r >= 2) sPick = 0; return r;
}

// Copies one file into the chosen folder (replacing it), in the background.
extern "C" void Sango2_BackupWrite(const char* name, const unsigned char* data, int len)
{
    NSString* n = [NSString stringWithUTF8String:name]; NSData* d = [NSData dataWithBytes:data length:len];
    dispatch_async(BackupQueue(), ^{
        int st; NSURL* dir = OpenFolder(&st); if (!dir) return;
        NSURL* f = [dir URLByAppendingPathComponent:n];
        NSError* ce = nil;
        [[[NSFileCoordinator alloc] initWithFilePresenter:nil] coordinateWritingItemAtURL:f options:NSFileCoordinatorWritingForReplacing
            error:&ce byAccessor:^(NSURL* out) { [d writeToURL:out options:NSDataWritingAtomic error:nil]; }];
        [dir stopAccessingSecurityScopedResource];
    });
}

// Copies the .SAV files of the chosen folder that are missing from destDir/SAVES, in the background.
extern "C" void Sango2_BackupRestore(const char* destDir)
{
    NSString* dest = [[NSString stringWithUTF8String:destDir] stringByAppendingPathComponent:@"SAVES"];
    dispatch_async(BackupQueue(), ^{
        int st; NSURL* dir = OpenFolder(&st); if (!dir) return;
        NSFileManager* fm = NSFileManager.defaultManager;
        NSArray<NSURL*>* files = [fm contentsOfDirectoryAtURL:dir includingPropertiesForKeys:nil options:0 error:nil];
        for (NSURL* u in files)
        {
            if (![u.pathExtension.uppercaseString isEqualToString:@"SAV"]) continue;
            NSString* target = [dest stringByAppendingPathComponent:u.lastPathComponent];
            if ([fm fileExistsAtPath:target]) continue;
            NSError* ce = nil;
            [[[NSFileCoordinator alloc] initWithFilePresenter:nil] coordinateReadingItemAtURL:u options:0 error:&ce
                byAccessor:^(NSURL* in) {
                    NSData* d = [NSData dataWithContentsOfURL:in];
                    if (d.length == 0) return;
                    [fm createDirectoryAtPath:dest withIntermediateDirectories:YES attributes:nil error:nil];
                    [d writeToFile:target atomically:YES];
                }];
        }
        [dir stopAccessingSecurityScopedResource];
    });
}

// ---- import: the player picks save files (.SAV) in the Files app --------------------------------------------------
// The picker hands back copies inside the app's temp folder; C# validates them and places them in free slots.
static volatile int sImport = 0;      // 0 idle, 1 picker open, 2 files chosen, 3 cancelled
static NSString* sImportPaths = @"";

@interface Sango2ImportDelegate : NSObject <UIDocumentPickerDelegate>
@end
@implementation Sango2ImportDelegate
- (void)documentPicker:(UIDocumentPickerViewController*)controller didPickDocumentsAtURLs:(NSArray<NSURL*>*)urls
{
    NSMutableArray<NSString*>* p = [NSMutableArray new];
    for (NSURL* u in urls) [p addObject:u.path];
    sImportPaths = [p componentsJoinedByString:@"\n"];
    sImport = p.count ? 2 : 3;
}
- (void)documentPickerWasCancelled:(UIDocumentPickerViewController*)controller { sImport = 3; }
@end
static Sango2ImportDelegate* sImportDelegate;

extern "C" void Sango2_ImportPick(void)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        sImport = 1;
        sImportDelegate = [Sango2ImportDelegate new];
        UIDocumentPickerViewController* p = [[UIDocumentPickerViewController alloc] initForOpeningContentTypes:@[UTTypeData] asCopy:YES];
        p.delegate = sImportDelegate; p.allowsMultipleSelection = YES;
        UIViewController* top = TopController();
        if (!top) { sImport = 3; return; }
        [top presentViewController:p animated:YES completion:nil];
    });
}

// 0 idle, 1 picker open, 3 cancelled; 2 = files chosen, their paths (one per line) are written to buf. 2 and 3 are reported once.
extern "C" int Sango2_ImportResult(char* buf, int cap)
{
    int r = sImport;
    if (r < 2) return r;
    if (r == 2 && buf && cap > 0) { strncpy(buf, sImportPaths.UTF8String, cap - 1); buf[cap - 1] = 0; }
    sImport = 0;
    return r;
}
