"""Files that the workbench can collect and preview locally."""

TEXT_SUFFIXES = {'.md', '.txt', '.json', '.csv', '.py', '.js', '.html', '.css', '.ps1', '.sql',
                 '.yaml', '.yml', '.toml', '.xml', '.log'}
IMAGE_TYPES = {'.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.webp': 'image/webp',
               '.gif': 'image/gif'}
PREVIEW_LIMIT = 6_000_000
