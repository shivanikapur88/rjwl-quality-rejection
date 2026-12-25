"""R128 (D3): cuts a long picture of a screen into pages that can be read. Used by package.py and by the private review folder."""
from PIL import Image


def parts(im, room, most=4, least=1):
    """R128 (D3): a long screen is cut into pages at a readable size, between two lines of the screen, instead of a strip on one page."""
    pic = Image.open(im).convert('RGB')
    width, height = pic.size
    if height * 616 / width <= room * 1.35: return [pic], False   # a little narrower than the page still reads well
    step, top, found = int(room * width / 616), 0, []
    pages = min(max(least, -(-height // (step * 88 // 100))), most); step = min(step, height // pages + step // 8)   # even pages, never a last one with two lines
    grey = pic.convert('L')
    while top < height and len(found) < most:
        end = min(height, top + step)
        if end < height:   # the calmest row in the last eighth of the page
            rows = [(max(line) - min(line), -y) for y in range(end - step // 8, end) for line in [grey.crop((0, y, width, y + 1)).tobytes()]]
            end = -min(rows)[1]
        found.append(pic.crop((0, top, width, end)))
        top = end
    return found, top < height
